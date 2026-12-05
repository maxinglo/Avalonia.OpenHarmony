# IME composition preview

The HarmonyOS `OH_TextEditorProxy` sends provisional text through its `SetPreviewText` callback.
The backend displays it using the focused Avalonia client's preedit API and uses UTF-16 offsets
for the provisional selection, caret, and surrounding text reported to HarmonyOS. A standard
Avalonia `TextBox` displays the candidate over the selected or explicitly replaced range.
The committed `TextBox.Text` and its data bindings retain their original value while composing.

- An initial range of `-1, -1` uses the selected text or caret. A later `-1, -1` replaces the entire active preedit. Explicit ranges use absolute UTF-16 offsets and, during preedit, must remain within the active preview. Equal offsets insert at that position.
- `FinishTextPreview` commits the current candidate as one Avalonia text edit. `InsertText` during preedit commits the supplied final text in place of the candidate. An empty candidate clears provisional text. Reset, blur and external changes clear the temporary display. Password fields and clients without an Avalonia `TextPresenter` report that preview is unavailable.

The native editor routes Select All, Cut, Copy and Paste to the focused Avalonia
client. Cut requires a selection in an editable control. Copy and Cut honor password and
PIN privacy. Paste uses HarmonyOS clipboard authorization. Input type, enter action and
the placeholder travel through the native text configuration. HarmonyOS exposes no
corresponding setters for Avalonia's suggestion, casing, capitalization or locale
preferences. Private commands require an agreed IME and application protocol.

The [HarmonyOS IME text editor callback API](https://developer.huawei.com/consumer/en/doc/harmonyos-references/capi-inputmethod-text-editor-proxy-capi-h/)
defines the native surface. The [input method engine API](https://developer.huawei.com/consumer/en/doc/harmonyos-references/js-apis-inputmethodengine/)
defines the range rules. The [ArkUI text field implementation](https://github.com/openharmony/arkui_ace_engine/blob/master/frameworks/core/components_ng/pattern/text_field/text_field_pattern.cpp)
shows how Finish and Insert handle active preview.

## HarmonyOS device check

Build the Platform Showcase with `-TraceImePreview`, open the text field, and use an input method that sends composing-text callbacks. Confirm the preedit appears before commit, then confirm the committed value remains correct. A keyboard that sends only committed text cannot exercise preedit.

### Optional callback diagnostics

The `-TraceImePreview` build variant enables `OpenHarmonyInputDiagnostics.TraceImePreview` and uses an `ime-preview` subdirectory under the usual build and package directories.

Filter `AvaloniaOHOS` logs to the current Platform Showcase process. `IME preview config` reports the advertised flag and
the SDK setter result. `IME preview set` reports the UTF-16 length, requested range and returned status.
`IME preview finish` reports the pending preedit length and range when processed by the dispatcher.
`IME commit` and Platform Showcase's `Text length` record accepted text edits. The preview diagnostics never
report text contents, and sensitive fields skip preview and text length logging.
