#include <stddef.h>
#include <stdint.h>

#define EXPORT __declspec(dllexport)

// The Windows test DLL links without a C runtime.
int _fltused;

typedef struct {
    int32_t id, parent;
    uint32_t state;
    int32_t left, top, right, bottom, scrollOffset;
    const char *role, *name;
} NativeNode;

typedef struct {
    NativeNode node;
    uint32_t actions, flags;
    double minimum, maximum, value;
    int32_t selectionStart, selectionEnd, caret;
    int32_t itemIndex, firstItemIndex, lastItemIndex, itemCount;
    int32_t rows, columns, row, column, rowSpan, columnSpan;
    int32_t zIndex, liveSetting;
    float opacity;
    const char *text, *hint, *description, *identifier;
    uint32_t backgroundArgb;
    float blurRadius;
} NativeNodeV2;

_Static_assert(sizeof(NativeNode) == 48 && offsetof(NativeNode, role) == 32, "legacy node layout");
_Static_assert(sizeof(NativeNodeV2) == 184 && offsetof(NativeNodeV2, opacity) == 140 &&
    offsetof(NativeNodeV2, text) == 144 && offsetof(NativeNodeV2, identifier) == 168 &&
    offsetof(NativeNodeV2, backgroundArgb) == 176 && offsetof(NativeNodeV2, blurRadius) == 180, "v2 node layout");

enum { Button, SelectionItem, Editor, Scroll, LiveStatus, Range, ProbeNodeCount };
static const char *const names[ProbeNodeCount] = {
    "Invoke probe", "List first choice", "Editable text", "Vertical scroll", "Initial status", "Range probe"
};
static int32_t ids[ProbeNodeCount];
static int32_t nodeCount;
static uint32_t observed;
static int32_t eventCounts[9];

enum {
    LegacySnapshot = 1 << 0, ExtendedSnapshot = 1 << 1, LegacyButton = 1 << 2,
    EditorUtf8 = 1 << 3, EditorDetails = 1 << 4, SelectionUtf16 = 1 << 5,
    ExportedRange = 1 << 6, SelectionFlag = 1 << 7, PasswordRedacted = 1 << 8,
    PasswordLeaked = 1 << 9, ChangedRange = 1 << 10, Utf8Announcement = 1 << 11,
    ScrolledPixels = 1 << 12
};

static const char *const secret = "Never publish this";
static int equal(const char *left, const char *right)
{
    if (!left || !right)
        return left == right;
    for (; *left && *left == *right; ++left, ++right) {}
    return *left == *right;
}

static int contains(const char *text, const char *part)
{
    for (; text && *text; ++text) {
        const char *candidate = text;
        const char *expected = part;
        for (; *expected && *expected == *candidate; ++expected, ++candidate) {}
        if (!*expected) return 1;
    }
    return 0;
}

static void begin_snapshot(int32_t count, uint32_t version)
{
    nodeCount = count;
    observed |= version;
    for (int32_t index = 0; index < ProbeNodeCount; ++index)
        ids[index] = 0;
}

static void observe_node(const NativeNode *node)
{
    for (int32_t index = 0; index < ProbeNodeCount; ++index)
        if (equal(node->name, names[index]))
            ids[index] = node->id;
    if (equal(node->name, names[Button]) && equal(node->role, "Button") && (node->state & 9) == 9 &&
        node->left < node->right && node->top < node->bottom)
        observed |= LegacyButton;
    if (equal(node->name, names[Scroll]) && node->scrollOffset > 0)
        observed |= ScrolledPixels;
    if (contains(node->name, secret))
        observed |= PasswordLeaked;
}

EXPORT void avaoh_submit_accessibility(int64_t surface, int64_t generation, const NativeNode *nodes, int32_t count)
{
    if (surface != 101 || generation != 701)
        return;
    begin_snapshot(count, LegacySnapshot);
    for (int32_t index = 0; index < count; ++index)
        observe_node(&nodes[index]);
}

#ifndef LEGACY_ONLY
EXPORT void avaoh_submit_accessibility_v2(int64_t surface, int64_t generation, const NativeNodeV2 *nodes, int32_t count)
{
    if (surface != 101 || generation != 701)
        return;
    begin_snapshot(count, ExtendedSnapshot);
    for (int32_t index = 0; index < count; ++index) {
        const NativeNodeV2 *source = &nodes[index];
        observe_node(&source->node);
        if (equal(source->node.name, names[Editor])) {
            if (equal(source->text, "A\xF0\x9F\x8E\xA7" "B\xE4\xB8\xAD")) observed |= EditorUtf8;
            if (equal(source->hint, "Enter test text") && equal(source->identifier, "test-editor") &&
                contains(source->description, "Unicode edit description") && (source->flags & 8) != 0 &&
                (source->actions & (1 << 7 | 1 << 8 | 1 << 9)) == (1 << 7 | 1 << 8 | 1 << 9) && source->opacity == 1.0f)
                observed |= EditorDetails;
            if (source->selectionStart == 1 && source->selectionEnd == 3) observed |= SelectionUtf16;
        }
        if (equal(source->node.name, names[Range]) && (source->flags & (1 << 11)) &&
            source->minimum == 10 && source->maximum == 100) {
            if (source->value == 30) observed |= ExportedRange;
            if (source->value == 64) observed |= ChangedRange;
        }
        if (equal(source->node.name, names[SelectionItem]) && (source->flags & 4)) observed |= SelectionFlag;
        if (equal(source->node.name, "Password editor") && (source->flags & 16) && !source->text &&
            source->selectionStart < 0 && source->selectionEnd < 0 && source->caret < 0)
            observed |= PasswordRedacted;
        if (contains(source->text, secret) || contains(source->hint, secret) || contains(source->description, secret) ||
            contains(source->identifier, secret))
            observed |= PasswordLeaked;
    }
}

EXPORT void avaoh_send_accessibility_event(int64_t surface, int64_t generation, int32_t node, uint32_t type,
    const char *announcement)
{
    if (surface != 101 || generation != 701 || node <= 0)
        return;
    switch (type) {
        case 0x20000000: if (node == 1) ++eventCounts[0]; break;
        case 0x00000001: if (node == ids[Button]) ++eventCounts[1]; break;
        case 0x00000004: if (node == ids[SelectionItem]) ++eventCounts[2]; break;
        case 0x00000010: if (node == ids[Editor]) ++eventCounts[3]; break;
        case 0x00001000: if (node == ids[Scroll]) ++eventCounts[4]; break;
        case 0x00000800: if (node == 1) ++eventCounts[5]; break;
        case 0x00000020: if (node == 1) ++eventCounts[6]; break;
        case 0x10000000:
            ++eventCounts[7];
            if (equal(announcement, "Ready \xE4\xB8\xAD \xF0\x9F\x8E\xA7")) observed |= Utf8Announcement;
            if (contains(announcement, secret)) observed |= PasswordLeaked;
            break;
        default: ++eventCounts[8]; break;
    }
}
#endif

EXPORT int32_t GetProbeNodeId(int32_t kind) { return ids[kind]; }
EXPORT int32_t GetProbeNodeCount(void) { return nodeCount; }
EXPORT uint32_t GetProbeObservations(void) { return observed; }
EXPORT int32_t GetProbeEventCount(int32_t kind) { return eventCounts[kind]; }
