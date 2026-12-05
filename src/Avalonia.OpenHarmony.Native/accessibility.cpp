#include "accessibility.h"

#include <arkui/native_interface.h>
#include <arkui/native_interface_accessibility.h>
#include <arkui/native_node.h>
#include <arkui/native_node_napi.h>
#ifdef AVALONIA_OHOS_TRACE_ACCESSIBILITY_SCROLL
#include <hilog/log.h>
#endif
#include <algorithm>
#include <array>
#include <charconv>
#include <cinttypes>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <limits>
#include <memory>
#include <mutex>
#include <new>
#include <string>
#include <string_view>
#include <tuple>
#include <type_traits>
#include <unordered_map>
#include <unordered_set>
#include <vector>

namespace {
constexpr int32_t Root = 1;
constexpr int32_t RootParent = -2100000;
constexpr int32_t MaximumNodes = 4096;
constexpr size_t MaximumNameBytes = 32768;
constexpr uint32_t Enabled = 1, Focusable = 2, InputFocused = 4, Invokable = 8;
constexpr uint32_t Scrollable = 16, CanScrollForward = 32, CanScrollBackward = 64;
enum ManagedAction : int32_t {
    Invoke, MoveForward, MoveBackward, LongPress, CopyText, PasteText, CutText, SelectText, SetText, SetCaret
};
constexpr uint32_t ActionBit(ManagedAction action) { return 1u << action; }
constexpr uint32_t Checkable = 1u << 0, Checked = 1u << 1, Selected = 1u << 2, Editable = 1u << 3,
    Password = 1u << 4, IsHint = 1u << 5, Heading = 1u << 6, MultipleSelection = 1u << 7,
    Mixed = 1u << 10, HasRange = 1u << 11, HasBackground = 1u << 12, HitTestInvisible = 1u << 13;
constexpr auto Ok = ARKUI_ACCESSIBILITY_NATIVE_RESULT_SUCCESSFUL;
constexpr auto Missing = ARKUI_ACCESSIBILITY_NATIVE_RESULT_FAILED;
constexpr auto Invalid = ARKUI_ACCESSIBILITY_NATIVE_RESULT_BAD_PARAMETER;
constexpr auto NoMemory = ARKUI_ACCESSIBILITY_NATIVE_RESULT_OUT_OF_MEMORY;
constexpr auto GainFocus = ARKUI_ACCESSIBILITY_NATIVE_ACTION_TYPE_GAIN_ACCESSIBILITY_FOCUS;
constexpr auto ClearFocus = ARKUI_ACCESSIBILITY_NATIVE_ACTION_TYPE_CLEAR_ACCESSIBILITY_FOCUS;
constexpr std::array PlatformActions{
    ARKUI_ACCESSIBILITY_NATIVE_ACTION_TYPE_CLICK,
    ARKUI_ACCESSIBILITY_NATIVE_ACTION_TYPE_SCROLL_FORWARD,
    ARKUI_ACCESSIBILITY_NATIVE_ACTION_TYPE_SCROLL_BACKWARD,
    ARKUI_ACCESSIBILITY_NATIVE_ACTION_TYPE_LONG_CLICK,
    ARKUI_ACCESSIBILITY_NATIVE_ACTION_TYPE_COPY,
    ARKUI_ACCESSIBILITY_NATIVE_ACTION_TYPE_PASTE,
    ARKUI_ACCESSIBILITY_NATIVE_ACTION_TYPE_CUT,
    ARKUI_ACCESSIBILITY_NATIVE_ACTION_TYPE_SELECT_TEXT,
    ARKUI_ACCESSIBILITY_NATIVE_ACTION_TYPE_SET_TEXT,
    ARKUI_ACCESSIBILITY_NATIVE_ACTION_TYPE_SET_CURSOR_POSITION,
};
#ifdef AVALONIA_OHOS_TRACE_ACCESSIBILITY_SCROLL
constexpr unsigned AccessibilityLogDomain = 0x0202;
constexpr char AccessibilityLogTag[] = "AvaloniaOHOS";
#endif

struct NativeNode {
    int32_t id, parent;
    uint32_t state;
    int32_t left, top, right, bottom, scrollOffset;
    const char* role;
    const char* name;
};
// The optional scroll offset uses the existing padding before the string pointers.
static_assert(sizeof(NativeNode) == 48 && offsetof(NativeNode, scrollOffset) == 28 && offsetof(NativeNode, role) == 32,
    "Accessibility ABI must match the C# blittable node.");

struct NativeNodeV2 {
    NativeNode legacy;
    uint32_t actions, metadataFlags;
    double minimum, maximum, value;
    int32_t selectionStart, selectionEnd, caret, itemIndex, firstItemIndex, lastItemIndex, itemCount;
    int32_t rows, columns, row, column, rowSpan, columnSpan, zIndex, liveSetting;
    float opacity;
    const char* text;
    const char* hint;
    const char* description;
    const char* identifier;
    uint32_t backgroundArgb;
    float blurRadius;
};
static_assert(sizeof(NativeNodeV2) == 184 && offsetof(NativeNodeV2, actions) == 48 &&
    offsetof(NativeNodeV2, minimum) == 56 && offsetof(NativeNodeV2, opacity) == 140 &&
    offsetof(NativeNodeV2, text) == 144 && offsetof(NativeNodeV2, backgroundArgb) == 176,
    "Versioned accessibility ABI must match the C# blittable node.");

struct Semantics {
    uint32_t flags = 0;
    ArkUI_AccessibleRangeInfo range{};
    int32_t selectionStart = -1, selectionEnd = -1, caret = -1;
    int32_t itemIndex = -1, firstItemIndex = -1, lastItemIndex = -1, itemCount = -1;
    int32_t rows = -1, columns = -1, row = -1, column = -1, rowSpan = -1, columnSpan = -1, zIndex = 0;
    uint32_t backgroundArgb = 0;
    float opacity = 1.0f, blurRadius = -1.0f;
    std::string text, hint, description, identifier;
};

struct Node {
    int32_t id, parent;
    uint32_t state;
    ArkUI_AccessibleRect bounds;
    int32_t scrollOffset;
    std::string role, name;
    uint32_t actions = 0;
    Semantics semantics{};
    std::vector<int64_t> children{};
};

struct Tree {
    std::vector<int32_t> order;
    std::unordered_map<int32_t, Node> nodes;
};

struct Registration {
    int64_t surface, generation;
    std::string instance;
    ArkUI_NativeNodeAPI_1* nodeApi;
    ArkUI_NodeContentHandle content;
    ArkUI_NodeHandle overlay;
    accessibility::Configure configure;
    accessibility::Invoke invoke;
    accessibility::Action action;
    accessibility::ActionV2 actionV2;
    ArkUI_AccessibilityProvider* provider = nullptr;
    napi_threadsafe_function events = nullptr;
    std::shared_ptr<const Tree> tree{};
    int32_t focus = 0;
};

std::mutex StateLock;
std::unordered_map<int64_t, std::unique_ptr<Registration>> Registrations;
int64_t NextRegistration = 0;

Registration* FindRegistration(int64_t surface)
{
    const auto entry = Registrations.find(surface);
    return entry == Registrations.end() ? nullptr : entry->second.get();
}

Registration* FindRegistration(const char* instance)
{
    if (instance == nullptr)
        return nullptr;
    const auto entry = std::find_if(Registrations.begin(), Registrations.end(), [instance](const auto& item) {
        return item.second->instance == instance;
    });
    return entry == Registrations.end() ? nullptr : entry->second.get();
}

struct Query {
    std::shared_ptr<const Tree> tree;
    int32_t focus = 0;
};

Query Read(const char* instance)
{
    std::lock_guard lock(StateLock);
    const auto* registration = FindRegistration(instance);
    if (registration == nullptr)
        return {};
    return {registration->tree, registration->focus};
}

const Node* Find(const Tree& tree, int64_t id)
{
    if (id == -1) id = Root;
    if (id <= 0 || id > INT32_MAX)
        return nullptr;
    const auto found = tree.nodes.find(static_cast<int32_t>(id));
    return found == tree.nodes.end() ? nullptr : &found->second;
}

bool SupportsScroll(const Node& node)
{
    return (node.actions & (ActionBit(MoveForward) | ActionBit(MoveBackward))) != 0;
}

bool Navigable(const Node& node)
{
    const auto& semantics = node.semantics;
    return node.id != Root && (!node.name.empty() || !semantics.text.empty() || !semantics.hint.empty() ||
        !semantics.description.empty() || (node.state & Focusable) != 0 || node.actions != 0 ||
        (semantics.flags & (Checkable | Selected | Editable | Heading | HasRange)) != 0);
}

int32_t Fill(const Query& query, const Node& node, ArkUI_AccessibilityElementInfo* info)
{
    if (!info) return NoMemory;
    // ArkUI hit tests in CustomNode coordinates and applies the host transform for screen queries.
    auto bounds = node.bounds;
    OH_ArkUI_AccessibilityElementInfoSetElementId(info, node.id);
    OH_ArkUI_AccessibilityElementInfoSetParentId(info, node.id == Root ? RootParent : node.parent);
    OH_ArkUI_AccessibilityElementInfoSetComponentType(info, node.role.c_str());
    OH_ArkUI_AccessibilityElementInfoSetAccessibilityText(info, node.name.c_str());
    OH_ArkUI_AccessibilityElementInfoSetScreenRect(info, &bounds);
    OH_ArkUI_AccessibilityElementInfoSetVisible(info, true);
    OH_ArkUI_AccessibilityElementInfoSetEnabled(info, (node.state & Enabled) != 0);
    const auto scrollable = SupportsScroll(node);
    OH_ArkUI_AccessibilityElementInfoSetScrollable(info, scrollable);
    const auto navigable = Navigable(node);
    OH_ArkUI_AccessibilityElementInfoSetFocusable(info, navigable);
    OH_ArkUI_AccessibilityElementInfoSetFocused(info, (node.state & InputFocused) != 0);
    OH_ArkUI_AccessibilityElementInfoSetAccessibilityFocused(info, node.id == query.focus);
    OH_ArkUI_AccessibilityElementInfoSetAccessibilityLevel(info, navigable ? "yes" : "no");
    if (!node.children.empty()) {
        auto ids = node.children;
        OH_ArkUI_AccessibilityElementInfoSetChildNodeIds(info, static_cast<int32_t>(ids.size()), ids.data());
    }
    const auto& extra = node.semantics;
    const auto flags = extra.flags;
    const auto password = (flags & Password) != 0;
    if (!password && !extra.text.empty())
        OH_ArkUI_AccessibilityElementInfoSetContents(info, extra.text.c_str());
    if (!extra.hint.empty())
        OH_ArkUI_AccessibilityElementInfoSetHintText(info, extra.hint.c_str());
    if (!extra.description.empty())
        OH_ArkUI_AccessibilityElementInfoSetAccessibilityDescription(info, extra.description.c_str());
    if (!extra.identifier.empty())
        OH_ArkUI_AccessibilityElementInfoSetComponentIdentifier(info, extra.identifier.c_str());
    // ArkUI's boolean has no mixed value. Its description carries the localized mixed state.
    OH_ArkUI_AccessibilityElementInfoSetCheckable(info, (flags & Checkable) != 0 && (flags & Mixed) == 0);
    OH_ArkUI_AccessibilityElementInfoSetChecked(info, (flags & Checked) != 0);
    OH_ArkUI_AccessibilityElementInfoSetSelected(info, (flags & Selected) != 0);
    OH_ArkUI_AccessibilityElementInfoSetEditable(info, (flags & Editable) != 0);
    OH_ArkUI_AccessibilityElementInfoSetIsPassword(info, password);
    OH_ArkUI_AccessibilityElementInfoSetIsHint(info, (flags & IsHint) != 0);
    OH_ArkUI_AccessibilityElementInfoSetZIndex(info, extra.zIndex);
    OH_ArkUI_AccessibilityElementInfoSetAccessibilityOpacity(info, extra.opacity);
    if ((flags & HasBackground) != 0) {
        char color[10];
        std::snprintf(color, sizeof(color), "#%08" PRIX32, extra.backgroundArgb);
        OH_ArkUI_AccessibilityElementInfoSetBackgroundColor(info, color);
    }
    if (extra.blurRadius >= 0) {
        char blur[64];
        const auto result = std::to_chars(blur, blur + sizeof(blur) - 3, extra.blurRadius, std::chars_format::fixed, 2);
        if (result.ec == std::errc{}) {
            std::memcpy(result.ptr, "vp", 3);
            OH_ArkUI_AccessibilityElementInfoSetBlur(info, blur);
        }
    }
    OH_ArkUI_AccessibilityElementInfoSetHitTestBehavior(info,
        (flags & HitTestInvisible) != 0 ? "HitTestMode.None" : "HitTestMode.Default");
    if ((flags & HasRange) != 0) {
        auto range = extra.range;
        OH_ArkUI_AccessibilityElementInfoSetRangeInfo(info, &range);
    }
    if (extra.rows > 0 && extra.columns > 0) {
        ArkUI_AccessibleGridInfo grid{extra.rows, extra.columns, (flags & MultipleSelection) != 0 ? 1 : 0};
        OH_ArkUI_AccessibilityElementInfoSetGridInfo(info, &grid);
    }
    if (extra.row >= 0 && extra.column >= 0 && extra.rowSpan > 0 && extra.columnSpan > 0) {
        ArkUI_AccessibleGridItemInfo item{(flags & Heading) != 0, (flags & Selected) != 0,
            extra.column, extra.row, extra.columnSpan, extra.rowSpan};
        OH_ArkUI_AccessibilityElementInfoSetGridItemInfo(info, &item);
    }
    if (!password && extra.selectionStart >= 0 && extra.selectionEnd >= extra.selectionStart) {
        OH_ArkUI_AccessibilityElementInfoSetSelectedTextStart(info, extra.selectionStart);
        OH_ArkUI_AccessibilityElementInfoSetSelectedTextEnd(info, extra.selectionEnd);
    }
    if (extra.itemIndex >= 0)
        OH_ArkUI_AccessibilityElementInfoSetCurrentItemIndex(info, extra.itemIndex);
    if (extra.firstItemIndex >= 0)
        OH_ArkUI_AccessibilityElementInfoSetStartItemIndex(info, extra.firstItemIndex);
    if (extra.lastItemIndex >= 0)
        OH_ArkUI_AccessibilityElementInfoSetEndItemIndex(info, extra.lastItemIndex);
    if (extra.itemCount >= 0)
        OH_ArkUI_AccessibilityElementInfoSetItemCount(info, extra.itemCount);
    if (scrollable && node.scrollOffset >= 0)
        OH_ArkUI_AccessibilityElementInfoSetAccessibilityOffset(info, node.scrollOffset);
    if (navigable) {
        ArkUI_AccessibleAction actions[2 + PlatformActions.size()]{{GainFocus, ""}, {ClearFocus, ""}};
        int32_t count = 2;
        OH_ArkUI_AccessibilityElementInfoSetClickable(info, (node.actions & ActionBit(Invoke)) != 0);
        OH_ArkUI_AccessibilityElementInfoSetLongClickable(info, (node.actions & ActionBit(LongPress)) != 0);
        for (size_t index = 0; index < PlatformActions.size(); ++index)
            if ((node.actions & (1u << index)) != 0) actions[count++] = {PlatformActions[index], ""};
        OH_ArkUI_AccessibilityElementInfoSetOperationActions(info, count, actions);
    }
    return Ok;
}

int32_t FindById(const char* instance, int64_t id, ArkUI_AccessibilitySearchMode mode, int32_t,
    ArkUI_AccessibilityElementInfoList* list)
{
    const auto query = Read(instance);
    const auto* node = query.tree ? Find(*query.tree, id) : nullptr;
    if (!list || !node) return Missing;

    std::unordered_set<int32_t> added;
    const auto append = [&](const Node& element) {
        return added.insert(element.id).second
            ? Fill(query, element, OH_ArkUI_AddAndGetAccessibilityElementInfo(list)) : Ok;
    };
    if (append(*node) != Ok) return NoMemory;
    const auto& tree = *query.tree;
    if (mode & ARKUI_ACCESSIBILITY_NATIVE_SEARCH_MODE_PREFETCH_PREDECESSORS) {
        for (auto* parent = Find(tree, node->parent); parent; parent = Find(tree, parent->parent))
            if (append(*parent) != Ok) return NoMemory;
    }
    if (mode & ARKUI_ACCESSIBILITY_NATIVE_SEARCH_MODE_PREFETCH_SIBLINGS) {
        if (const auto* parent = Find(tree, node->parent))
            for (const auto child : parent->children)
                if (append(*Find(tree, child)) != Ok) return NoMemory;
    }
    const bool recursive = (mode & ARKUI_ACCESSIBILITY_NATIVE_SEARCH_MODE_PREFETCH_RECURSIVE_CHILDREN) != 0;
    if (recursive || (mode & ARKUI_ACCESSIBILITY_NATIVE_SEARCH_MODE_PREFETCH_CHILDREN)) {
        auto children = node->children;
        for (size_t index = 0; index < children.size(); index++) {
            const auto* child = Find(tree, children[index]);
            if (append(*child) != Ok) return NoMemory;
            if (recursive) children.insert(children.end(), child->children.begin(), child->children.end());
        }
    }
    return Ok;
}

int32_t FindByText(const char* instance, int64_t id, const char* text, int32_t,
    ArkUI_AccessibilityElementInfoList* list)
{
    const auto query = Read(instance);
    const auto* root = query.tree ? Find(*query.tree, id) : nullptr;
    if (!list || !root || !text || !*text) return Invalid;
    std::vector<int64_t> search{root->id};
    for (size_t index = 0; index < search.size(); index++) {
        const auto* element = Find(*query.tree, search[index]);
        const auto& extra = element->semantics;
        if ((element->name.find(text) != std::string::npos || extra.text.find(text) != std::string::npos ||
            extra.hint.find(text) != std::string::npos || extra.description.find(text) != std::string::npos) &&
            Fill(query, *element, OH_ArkUI_AddAndGetAccessibilityElementInfo(list)) != Ok)
            return NoMemory;
        search.insert(search.end(), element->children.begin(), element->children.end());
    }
    return Ok;
}

bool InSubtree(const Tree& tree, const Node& root, const Node& node)
{
    for (auto* current = &node; current; current = Find(tree, current->parent))
        if (current->id == root.id) return true;
    return false;
}

int32_t FindFocused(const char* instance, int64_t id, ArkUI_AccessibilityFocusType type, int32_t,
    ArkUI_AccessibilityElementInfo* info)
{
    const auto query = Read(instance);
    const auto* root = query.tree ? Find(*query.tree, id) : nullptr;
    if (!root) return Missing;
    const auto& tree = *query.tree;
    if (type == ARKUI_ACCESSIBILITY_NATIVE_FOCUS_TYPE_ACCESSIBILITY) {
        const auto* node = Find(tree, query.focus);
        if (node && InSubtree(tree, *root, *node)) return Fill(query, *node, info);
    } else if (type == ARKUI_ACCESSIBILITY_NATIVE_FOCUS_TYPE_INPUT) {
        for (const auto candidate : tree.order) {
            const auto& node = tree.nodes.at(candidate);
            if ((node.state & InputFocused) != 0 && InSubtree(tree, *root, node)) return Fill(query, node, info);
        }
    }
    return Missing;
}

const Node* FindNext(const Tree& tree, const Node& node, ArkUI_AccessibilityFocusMoveDirection direction)
{
    if (direction == ARKUI_ACCESSIBILITY_NATIVE_DIRECTION_FORWARD) {
        auto next = std::find(tree.order.begin(), tree.order.end(), node.id) + 1;
        for (; next != tree.order.end(); ++next)
            if (const auto& candidate = tree.nodes.at(*next); Navigable(candidate)) return &candidate;
        return nullptr;
    }
    if (direction == ARKUI_ACCESSIBILITY_NATIVE_DIRECTION_BACKWARD) {
        auto next = node.id == Root ? tree.order.rbegin() :
            std::find(tree.order.rbegin(), tree.order.rend(), node.id) + 1;
        for (; next != tree.order.rend(); ++next)
            if (const auto& candidate = tree.nodes.at(*next); Navigable(candidate)) return &candidate;
        return nullptr;
    }

    const auto horizontal = direction == ARKUI_ACCESSIBILITY_NATIVE_DIRECTION_LEFT ||
        direction == ARKUI_ACCESSIBILITY_NATIVE_DIRECTION_RIGHT;
    const auto vertical = direction == ARKUI_ACCESSIBILITY_NATIVE_DIRECTION_UP ||
        direction == ARKUI_ACCESSIBILITY_NATIVE_DIRECTION_DOWN;
    if (!horizontal && !vertical) return nullptr;
    const auto reversed = direction == ARKUI_ACCESSIBILITY_NATIVE_DIRECTION_LEFT ||
        direction == ARKUI_ACCESSIBILITY_NATIVE_DIRECTION_UP;
    if (node.id == Root) return FindNext(tree, node, reversed ? ARKUI_ACCESSIBILITY_NATIVE_DIRECTION_BACKWARD :
        ARKUI_ACCESSIBILITY_NATIVE_DIRECTION_FORWARD);

    const auto coordinates = [horizontal, reversed](const ArkUI_AccessibleRect& bounds) {
        const int64_t start = horizontal ? bounds.leftTopX : bounds.leftTopY;
        const int64_t end = horizontal ? bounds.rightBottomX : bounds.rightBottomY;
        return std::array<int64_t, 4>{reversed ? -end : start, reversed ? -start : end,
            horizontal ? bounds.leftTopY : bounds.leftTopX, horizontal ? bounds.rightBottomY : bounds.rightBottomX};
    };
    const auto origin = coordinates(node.bounds);
    const Node* nearest = nullptr;
    std::tuple<bool, int64_t, int64_t, int64_t> best{};
    for (const auto id : tree.order) {
        const auto& candidate = tree.nodes.at(id);
        if (id == node.id || !Navigable(candidate)) continue;
        const auto rect = coordinates(candidate.bounds);
        const auto majorCenter = rect[0] + rect[1] - origin[0] - origin[1];
        if (majorCenter <= 0) continue;
        const auto majorGap = std::max<int64_t>(0, rect[0] - origin[1]);
        const auto minorGap = std::max<int64_t>({0, rect[2] - origin[3], origin[2] - rect[3]});
        const auto minorCenter = std::abs(rect[2] + rect[3] - origin[2] - origin[3]);
        const auto score = std::tuple{minorGap != 0, majorGap + minorGap, majorCenter, minorCenter};
        if (!nearest || score < best) {
            nearest = &candidate;
            best = score;
        }
    }
    return nearest;
}

int32_t NextFocus(const char* instance, int64_t id, ArkUI_AccessibilityFocusMoveDirection direction, int32_t,
    ArkUI_AccessibilityElementInfo* info)
{
    const auto query = Read(instance);
    const auto* node = query.tree ? Find(*query.tree, id) : nullptr;
    const auto* next = node ? FindNext(*query.tree, *node, direction) : nullptr;
    return next ? Fill(query, *next, info) : Missing;
}

const char* Argument(ArkUI_AccessibilityActionArguments* arguments, const char* key)
{
    char* value = nullptr;
    if (arguments && OH_ArkUI_FindAccessibilityActionArgumentByKey(arguments, key, &value) == Ok)
        return value;
    return nullptr;
}

bool IndexArgument(ArkUI_AccessibilityActionArguments* arguments, const char* key, int32_t& index)
{
    const auto* value = Argument(arguments, key);
    if (!value) return false;
    const std::string_view text(value);
    const auto end = text.data() + text.size();
    const auto parsed = std::from_chars(text.data(), end, index);
    return parsed.ec == std::errc{} && parsed.ptr == end && index >= 0;
}

bool SelectionDirection(ArkUI_AccessibilityActionArguments* arguments, int32_t& forward)
{
    const auto* value = Argument(arguments, "selectTextInForWard");
    if (!value) value = Argument(arguments, "selectTextInForward");
    if (!value || std::string_view(value) == "true" || std::string_view(value) == "1") {
        forward = 1;
        return true;
    }
    if (std::string_view(value) == "false" || std::string_view(value) == "0") {
        forward = 0;
        return true;
    }
    return false;
}

bool QueueEvent(const Registration& registration, int32_t id, ArkUI_AccessibilityEventType type,
    const char* announcement = nullptr);

int32_t Execute(const char* instance, int64_t id, ArkUI_Accessibility_ActionType action,
    ArkUI_AccessibilityActionArguments* arguments, int32_t)
{
    accessibility::Invoke invoke = nullptr;
    accessibility::Action legacy = nullptr;
    accessibility::ActionV2 dispatch = nullptr;
    int64_t surface, generation;
    int32_t nodeId;
    size_t actionIndex;
    {
        std::lock_guard lock(StateLock);
        auto* registration = FindRegistration(instance);
        if (!registration || !registration->tree) return Missing;
        const auto* node = Find(*registration->tree, id);
        if (!node) return Missing;

        if (action == ARKUI_ACCESSIBILITY_NATIVE_ACTION_TYPE_NEXT_HTML_ITEM ||
            action == ARKUI_ACCESSIBILITY_NATIVE_ACTION_TYPE_PREVIOUS_HTML_ITEM) {
            const auto direction = action == ARKUI_ACCESSIBILITY_NATIVE_ACTION_TYPE_NEXT_HTML_ITEM
                ? ARKUI_ACCESSIBILITY_NATIVE_DIRECTION_FORWARD : ARKUI_ACCESSIBILITY_NATIVE_DIRECTION_BACKWARD;
            const auto* next = FindNext(*registration->tree, *node, direction);
            return next && QueueEvent(*registration, next->id,
                ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_REQUEST_ACCESSIBILITY_FOCUS) ? Ok : Missing;
        }
        if (!Navigable(*node)) return Missing;
        if (action == GainFocus || action == ClearFocus) {
            if (action == GainFocus) registration->focus = node->id;
            else if (registration->focus == node->id) registration->focus = 0;
            return Ok;
        }

        const auto match = std::find(PlatformActions.begin(), PlatformActions.end(), action);
        if (match == PlatformActions.end()) return Missing;
        actionIndex = static_cast<size_t>(match - PlatformActions.begin());
        if ((node->actions & (1u << actionIndex)) == 0) return Missing;
        surface = registration->surface;
        generation = registration->generation;
        nodeId = node->id;
        invoke = registration->invoke;
        legacy = registration->action;
        dispatch = registration->actionV2;
    }

    int32_t start = -1, end = -1, forward = 1;
    const char* text = nullptr;
    if (actionIndex == SelectText && (!IndexArgument(arguments, "selectTextBegin", start) ||
        !IndexArgument(arguments, "selectTextEnd", end) || end < start || !SelectionDirection(arguments, forward)))
        return Invalid;
    if (actionIndex == SetCaret && !IndexArgument(arguments, "offset", start)) return Invalid;
    if (actionIndex == SetText) {
        text = Argument(arguments, "setText");
        if (!text) return Invalid;
    }
#ifdef AVALONIA_OHOS_TRACE_ACCESSIBILITY_SCROLL
    if (actionIndex == MoveForward || actionIndex == MoveBackward)
        OH_LOG_Print(LOG_APP, LOG_INFO, AccessibilityLogDomain, AccessibilityLogTag,
            "Accessibility scroll request: surface=%{public}lld node=%{public}d direction=%{public}s",
            static_cast<long long>(surface), nodeId, actionIndex == MoveForward ? "forward" : "backward");
#endif
    if (dispatch) dispatch(surface, generation, nodeId, static_cast<int32_t>(actionIndex), start, end, forward, text);
    else if (actionIndex == Invoke && invoke) invoke(surface, generation, nodeId);
    else if ((actionIndex == MoveForward || actionIndex == MoveBackward) && legacy)
        legacy(surface, generation, nodeId, static_cast<int32_t>(actionIndex));
    else return Missing;
    return Ok;
}

int32_t ClearFocused(const char* instance)
{
    std::lock_guard lock(StateLock);
    auto* registration = FindRegistration(instance);
    if (!registration) return Missing;
    const auto previous = registration->focus;
    registration->focus = 0;
    if (previous != 0) QueueEvent(*registration, previous,
        ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_ACCESSIBILITY_FOCUS_CLEARED);
    return Ok;
}

int32_t CursorPosition(const char* instance, int64_t id, int32_t, int32_t* position)
{
    if (!position) return Invalid;
    const auto query = Read(instance);
    const auto* node = query.tree ? Find(*query.tree, id) : nullptr;
    if (!node || node->semantics.caret < 0 || (node->semantics.flags & Password) != 0) return Missing;
    *position = node->semantics.caret;
    return Ok;
}

ArkUI_AccessibilityProviderCallbacksWithInstance Callbacks{
    FindById, FindByText, FindFocused, NextFocus, Execute, ClearFocused, CursorPosition
};

struct EventRequest {
    int64_t surface, generation;
    int32_t id;
    ArkUI_AccessibilityEventType type;
    Query query;
    std::string announcement;
};

void SendEventOnUi(ArkUI_AccessibilityProvider* provider, const EventRequest& request)
{
    const auto* node = request.query.tree ? Find(*request.query.tree, request.id) : nullptr;
    if (!provider || !node) return;

    const std::unique_ptr<ArkUI_AccessibilityEventInfo, decltype(&OH_ArkUI_DestoryAccessibilityEventInfo)>
        event(OH_ArkUI_CreateAccessibilityEventInfo(), OH_ArkUI_DestoryAccessibilityEventInfo);
    const std::unique_ptr<ArkUI_AccessibilityElementInfo, decltype(&OH_ArkUI_DestoryAccessibilityElementInfo)>
        element(OH_ArkUI_CreateAccessibilityElementInfo(), OH_ArkUI_DestoryAccessibilityElementInfo);
    if (!event || Fill(request.query, *node, element.get()) != Ok) return;

    OH_ArkUI_AccessibilityEventSetEventType(event.get(), request.type);
    OH_ArkUI_AccessibilityEventSetElementInfo(event.get(), element.get());
    if (request.type == ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_REQUEST_ACCESSIBILITY_FOCUS)
        OH_ArkUI_AccessibilityEventSetRequestFocusId(event.get(), node->id);
    if (request.type == ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_ANNOUNCE_FOR_ACCESSIBILITY &&
        !request.announcement.empty() && (node->semantics.flags & Password) == 0)
        OH_ArkUI_AccessibilityEventSetTextAnnouncedForAccessibility(event.get(), request.announcement.c_str());
    // ArkUI copies the native event and element before queuing delivery to the service.
    OH_ArkUI_SendAccessibilityAsyncEvent(provider, event.get(), [](int32_t) {});
}

void DispatchEvent(napi_env env, napi_value, void*, void* data)
{
    const std::unique_ptr<EventRequest> request(static_cast<EventRequest*>(data));
    if (!env || !request) return;
    try {
        ArkUI_AccessibilityProvider* provider;
        {
            std::lock_guard lock(StateLock);
            const auto* registration = FindRegistration(request->surface);
            if (!registration || registration->generation != request->generation) return;
            provider = registration->provider;
        }
        // Attachment, detachment, and dispatch share the owning ArkUI thread.
        SendEventOnUi(provider, *request);
    } catch (...) {
        // Exceptions cannot cross the ArkUI N-API trampoline.
    }
}

bool QueueEvent(const Registration& registration, int32_t id, ArkUI_AccessibilityEventType type,
    const char* announcement)
{
    if (!registration.events || !registration.tree) return false;
    try {
        const auto length = announcement ? strnlen(announcement, MaximumNameBytes + 1) : 0;
        if (length > MaximumNameBytes) return false;
        auto request = std::make_unique<EventRequest>(EventRequest{registration.surface, registration.generation,
            id, type, {registration.tree, registration.focus}, std::string(announcement ? announcement : "", length)});
        if (napi_call_threadsafe_function(registration.events, request.get(), napi_tsfn_nonblocking) != napi_ok)
            return false;
        request.release();
        return true;
    } catch (...) {
        // Preserve the provider and its snapshot if a notification cannot be allocated.
        return false;
    }
}

bool CreateEventDispatcher(napi_env env, napi_threadsafe_function& dispatcher)
{
    napi_value name;
    if (napi_create_string_utf8(env, "Avalonia accessibility events", NAPI_AUTO_LENGTH, &name) != napi_ok ||
        napi_create_threadsafe_function(env, nullptr, nullptr, name, 64, 1, nullptr, nullptr, nullptr,
            DispatchEvent, &dispatcher) != napi_ok)
        return false;
    if (napi_unref_threadsafe_function(env, dispatcher) != napi_ok) {
        napi_release_threadsafe_function(dispatcher, napi_tsfn_abort);
        dispatcher = nullptr;
        return false;
    }
    return true;
}

bool ConfigureOverlay(ArkUI_NativeNodeAPI_1* api, ArkUI_NodeHandle node)
{
    ArkUI_NumberValue extent{};
    extent.f32 = 1.0f;
    const ArkUI_AttributeItem fullSize{&extent, 1, nullptr, nullptr};
    ArkUI_NumberValue mode{};
    mode.i32 = ARKUI_HIT_TEST_MODE_NONE;
    const ArkUI_AttributeItem hitTest{&mode, 1, nullptr, nullptr};
    return api->setAttribute(node, NODE_WIDTH_PERCENT, &fullSize) == 0 &&
        api->setAttribute(node, NODE_HEIGHT_PERCENT, &fullSize) == 0 &&
        api->setAttribute(node, NODE_HIT_TEST_BEHAVIOR, &hitTest) == 0;
}
}

int32_t accessibility::Attach(napi_env env, napi_value nodeContent, int64_t surface, Configure configure, Invoke invoke,
    Action action, ActionV2 actionV2)
{
    if (!configure || (!invoke && !actionV2))
        return Invalid;
    int64_t generation;
    {
        std::lock_guard lock(StateLock);
        if (FindRegistration(surface))
            return Ok;
        generation = ++NextRegistration;
    }

    ArkUI_NodeContentHandle content = nullptr;
    if (OH_ArkUI_GetNodeContentFromNapiValue(env, nodeContent, &content) != 0 || !content)
        return Invalid;
    ArkUI_NativeNodeAPI_1* api = nullptr;
    OH_ArkUI_GetModuleInterface(ARKUI_NATIVE_NODE, ArkUI_NativeNodeAPI_1, api);
    if (!api) return Missing;
    auto node = api->createNode(ARKUI_NODE_CUSTOM);
    if (!node) return NoMemory;
    if (!ConfigureOverlay(api, node) || OH_ArkUI_NodeContent_AddNode(content, node) != 0) {
        api->disposeNode(node);
        return Missing;
    }
    auto registration = std::make_unique<Registration>(Registration{surface, generation,
        "avalonia-" + std::to_string(generation), api, content, node, configure, invoke, action, actionV2});
    auto result = OH_ArkUI_NativeModule_GetNativeAccessibilityProvider(&node, &registration->provider);
    if (result == Ok)
        result = registration->provider ? OH_ArkUI_AccessibilityProviderRegisterCallbackWithInstance(
            registration->instance.c_str(), registration->provider, &Callbacks) : Missing;
    if (result == Ok && actionV2 && !CreateEventDispatcher(env, registration->events)) result = Missing;
    if (result != Ok) {
        OH_ArkUI_NodeContent_RemoveNode(content, node);
        api->disposeNode(node);
        return result;
    }
    bool added;
    {
        std::lock_guard lock(StateLock);
        added = Registrations.try_emplace(surface, std::move(registration)).second;
    }
    if (!added) {
        if (registration->events) napi_release_threadsafe_function(registration->events, napi_tsfn_abort);
        OH_ArkUI_NodeContent_RemoveNode(content, node);
        api->disposeNode(node);
        return Ok;
    }
    configure(surface, generation, 1);
    return Ok;
}

void accessibility::Detach(int64_t surface)
{
    std::unique_ptr<Registration> previous;
    {
        std::lock_guard lock(StateLock);
        const auto entry = Registrations.find(surface);
        if (entry != Registrations.end()) {
            previous = std::move(entry->second);
            Registrations.erase(entry);
        }
    }
    if (previous) {
        try {
            if (previous->events && previous->tree) {
                const EventRequest close{surface, previous->generation, Root,
                    ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_PAGE_CLOSE, {previous->tree, previous->focus}, {}};
                SendEventOnUi(previous->provider, close);
            }
        } catch (...) {
            // Complete disposal even if ArkUI could not build the closing notification.
        }
        previous->configure(surface, previous->generation, 0);
        if (previous->events) napi_release_threadsafe_function(previous->events, napi_tsfn_abort);
        OH_ArkUI_NodeContent_RemoveNode(previous->content, previous->overlay);
        previous->nodeApi->disposeNode(previous->overlay);
    }
}

namespace {
std::string BoundedString(const char* value, size_t limit = MaximumNameBytes)
{
    if (!value) return {};
    auto length = strnlen(value, limit + 1);
    if (length > limit) {
        length = limit;
        while (length > 0 && (static_cast<unsigned char>(value[length]) & 0xc0) == 0x80) --length;
    }
    return std::string(value, length);
}

void AddSemantics(Node& node, const NativeNodeV2& source, bool hasVersionedCallback)
{
    auto& extra = node.semantics;
    extra.flags = source.metadataFlags;
    extra.range = {source.minimum, source.maximum, source.value};
    if (!std::isfinite(source.minimum) || !std::isfinite(source.maximum) || !std::isfinite(source.value) ||
        source.maximum < source.minimum)
        extra.flags &= ~HasRange;
    if ((extra.flags & Password) == 0) {
        extra.selectionStart = source.selectionStart;
        extra.selectionEnd = source.selectionEnd;
        extra.caret = source.caret;
        extra.text = BoundedString(source.text);
    } else if (source.text && !node.name.empty() && node.name == BoundedString(source.text)) {
        node.name.clear();
    }
    extra.itemIndex = source.itemIndex;
    extra.firstItemIndex = source.firstItemIndex;
    extra.lastItemIndex = source.lastItemIndex;
    extra.itemCount = source.itemCount;
    extra.rows = source.rows;
    extra.columns = source.columns;
    extra.row = source.row;
    extra.column = source.column;
    extra.rowSpan = source.rowSpan;
    extra.columnSpan = source.columnSpan;
    extra.zIndex = source.zIndex;
    if (std::isfinite(source.opacity)) extra.opacity = std::clamp(source.opacity, 0.0f, 1.0f);
    extra.backgroundArgb = source.backgroundArgb;
    if (std::isfinite(source.blurRadius)) extra.blurRadius = source.blurRadius;
    extra.hint = BoundedString(source.hint);
    extra.description = BoundedString(source.description);
    extra.identifier = BoundedString(source.identifier, 1024);

    if (hasVersionedCallback) {
        node.actions = (node.state & Enabled) != 0 ? source.actions & ((1u << PlatformActions.size()) - 1) : 0;
        if ((extra.flags & Password) != 0) node.actions &= ~(ActionBit(CopyText) | ActionBit(CutText));
    }
}

template<class Native>
void Submit(int64_t surface, int64_t generation, const Native* nodes, int32_t count)
{
    if (count < 0 || count > MaximumNodes || (count > 0 && !nodes)) return;
    try {
        bool versioned, canInvoke, canScroll;
        {
            std::lock_guard lock(StateLock);
            const auto* registration = FindRegistration(surface);
            if (!registration || registration->generation != generation) return;
            versioned = registration->actionV2 != nullptr;
            canInvoke = versioned || registration->invoke != nullptr;
            canScroll = versioned || registration->action != nullptr;
        }
        auto tree = std::make_shared<Tree>();
        tree->order.reserve(count);
        tree->nodes.reserve(count);
        for (int32_t index = 0; index < count; index++) {
            const auto& source = [&]() -> const NativeNode& {
                if constexpr (std::is_same_v<Native, NativeNodeV2>) return nodes[index].legacy;
                else return nodes[index];
            }();
            if (index == 0 ? source.id != Root || source.parent != 0 : source.id <= Root || source.parent <= 0)
                return;
            if (!source.role || !source.name || source.left >= source.right || source.top >= source.bottom)
                return;
            if (index > 0) {
                const auto parent = tree->nodes.find(source.parent);
                if (parent == tree->nodes.end()) return;
                parent->second.children.push_back(source.id);
            }
            Node node{source.id, source.parent, source.state,
                {source.left, source.top, source.right, source.bottom}, source.scrollOffset,
                BoundedString(source.role, 64), BoundedString(source.name)};
            if ((node.state & Enabled) != 0) {
                if (canInvoke && (node.state & Invokable) != 0) node.actions |= ActionBit(Invoke);
                if (canScroll && (node.state & Scrollable) != 0) {
                    if ((node.state & CanScrollForward) != 0) node.actions |= ActionBit(MoveForward);
                    if ((node.state & CanScrollBackward) != 0) node.actions |= ActionBit(MoveBackward);
                }
            }
            if constexpr (std::is_same_v<Native, NativeNodeV2>) AddSemantics(node, nodes[index], versioned);

            const auto inserted = tree->nodes.emplace(source.id, std::move(node));
            if (!inserted.second) return;
            tree->order.push_back(source.id);
        }
        std::lock_guard lock(StateLock);
        auto* registration = FindRegistration(surface);
        if (!registration || registration->generation != generation) return;
#ifdef AVALONIA_OHOS_TRACE_ACCESSIBILITY_SCROLL
        for (const auto id : tree->order) {
            const auto& node = tree->nodes.at(id);
            if (!SupportsScroll(node)) continue;
            const auto* previous = registration->tree ? Find(*registration->tree, id) : nullptr;
            if (previous && previous->state == node.state && previous->scrollOffset == node.scrollOffset) continue;
            OH_LOG_Print(LOG_APP, LOG_INFO, AccessibilityLogDomain, AccessibilityLogTag,
                "Accessibility scroll position: surface=%{public}lld node=%{public}d offset=%{public}d px "
                "forward=%{public}d backward=%{public}d", static_cast<long long>(surface), id, node.scrollOffset,
                (node.actions & ActionBit(MoveForward)) != 0, (node.actions & ActionBit(MoveBackward)) != 0);
        }
#endif
        const auto previousFocus = registration->focus;
        if (previousFocus != 0 && tree->nodes.find(previousFocus) == tree->nodes.end()) {
            registration->focus = 0;
            QueueEvent(*registration, previousFocus, ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_ACCESSIBILITY_FOCUS_CLEARED);
        }
        registration->tree = std::move(tree);
    } catch (...) {
        // Keep the previous complete snapshot when a replacement cannot be built.
    }
}
}

extern "C" void avaoh_submit_accessibility(int64_t surface, int64_t generation, const NativeNode* nodes, int32_t count)
{
    Submit(surface, generation, nodes, count);
}

extern "C" void avaoh_submit_accessibility_v2(int64_t surface, int64_t generation, const NativeNodeV2* nodes,
    int32_t count)
{
    Submit(surface, generation, nodes, count);
}

extern "C" void avaoh_send_accessibility_event(int64_t surface, int64_t generation, int32_t nodeId, int32_t eventType,
    const char* announcement)
{
    switch (eventType) {
        case ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_CLICKED:
        case ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_LONG_CLICKED:
        case ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_SELECTED:
        case ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_TEXT_UPDATE:
        case ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_PAGE_STATE_UPDATE:
        case ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_PAGE_CONTENT_UPDATE:
        case ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_SCROLLED:
        case ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_ACCESSIBILITY_FOCUSED:
        case ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_ACCESSIBILITY_FOCUS_CLEARED:
        case ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_REQUEST_ACCESSIBILITY_FOCUS:
        case ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_PAGE_OPEN:
        case ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_PAGE_CLOSE:
        case ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_ANNOUNCE_FOR_ACCESSIBILITY:
        case ARKUI_ACCESSIBILITY_NATIVE_EVENT_TYPE_FOCUS_NODE_UPDATE:
            break;
        default:
            return;
    }
    std::lock_guard lock(StateLock);
    const auto* registration = FindRegistration(surface);
    if (registration && registration->generation == generation)
        QueueEvent(*registration, nodeId, static_cast<ArkUI_AccessibilityEventType>(eventType), announcement);
}
