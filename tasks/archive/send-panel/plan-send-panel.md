# Implementation Plan: Send panel

Spec: [`tasks/spec-send-panel.md`](spec-send-panel.md). Task list: [`tasks/todo-send-panel.md`](todo-send-panel.md).
Branch: `feat/send-panel`, from `main` at `fe5a56e`. The maintainer creates it. Agents do not switch branches.

## Overview

The modal `SendDialog` becomes a resizable `SendPanel` on the right of the page, with the portal's layout: content type
dropdown, load from file, folding Broker and Custom properties, typed custom properties and repeat send. A successful
send closes the panel and shows a toast. `send_message` gets `replyTo`, `to` and `replyToSessionId`, and sends numbers and
booleans typed. That last change is **breaking** (2.0.0) and has a task and commit of its own. The work is twelve tasks
in one pull request, one commit per reviewed task, with a checkpoint every two to four tasks.

## Findings from the codebase

- `SendDialog.razor` is used in two places: `Explorer.razor:128` (a queue, or a subscription sending to its topic) and
  `Topic.razor:119`. Both close it in `SentAsync` and show the text on the page (`_actionInfo` in Explorer, `_sent` in
  Topic).
- `ReceivePanel.razor` and `.side-panel` in `app.css` (line 489) are the pattern for the panel: fixed on the right,
  26rem, not dimmed, Escape closes it.
- **Toasts are available in 5.1.0.** The installed package documents `INotificationService.ShowSuccessToastAsync`,
  `FluentToastProvider`, `LibraryConfiguration.Toast` and `ToastPosition`. `MainLayout.razor` renders `<FluentProviders/>`.
  Whether that includes the toast provider by default is checked in Task 1. `Program.cs:20` calls
  `AddFluentUIComponents()` with no options.
- `FluentInputFile` exists in 5.1.0. Blazor's own `InputFile` is the fallback.
- **The MCP tool already accepts numbers and booleans** and sends them as text: `ToolArguments.Properties`
  (`ToolArguments.cs:131`) uses `GetRawText()`, `docs/mcp-server.md:211` documents it, and `WriteToolsTests.cs:55-64`
  expects `"2.5"` and `"False"`. Changing this is the breaking change the maintainer accepted.
- `OutgoingMessage.ApplicationProperties` is `IReadOnlyDictionary<string, string>`. It is used in `MessageService.cs:170`
  and `WriteGuard.EncodedSize` (`WriteGuard.cs:307`). `MessageDetail.ApplicationProperties` (read side) stays strings.
- `BrowserScript` is the only owner of `explorer.js`, and every call fails soft. The width is stored through its
  existing `ReadAsync` and `WriteAsync`. Resizing needs one new module function that attaches pointer handlers to the
  handle.
- The bUnit base `ExplorerComponentTest` registers `AddFluentUIComponents()`, the services and `BrowserScript`.
  `ManualTimeProvider` exists for timed tests.
- Integration tests: `Messages/SendTests.cs` and `Mcp/SendMessageTests.cs`. The fixture is at the 50-entity limit, so new
  tests reuse their test class's entities.
- README screenshots `docs/images/send-dialog.png` and `-dark.png` show the old dialog, and `README.md:133` refers to
  them. They are replaced by `send-panel*.png`.

## Architecture Decisions

- **One component, `SendPanel`.** It takes over `SendDialog`'s parameters (`Target`, `RequiresSession`, `OnClose`,
  `OnSent`) and its send logic. Rendering it as a panel instead of a dialog does not change its contract with the pages.
- **The toast is shown by the page, not the panel.** The pages already own the "sent" text through `OnSent`. They swap
  the message bar for `INotificationService`, so the panel needs no new service and closing stays one path.
- **Typed values as `object`.** `OutgoingMessage.ApplicationProperties` becomes `IReadOnlyDictionary<string, object>`,
  holding only `string`, `long`, `double`, `bool` or `DateTimeOffset`. One parser (`PropertyValue`) serves the panel
  (from text and a type) and the tool (from a `JsonElement`). The size check counts the invariant text form.
- **Width in rem, kept by the panel.** The JS helper reports the dragged width in pixels. The panel converts it, clamps
  it to 26rem and 90% of the window, and stores it through `BrowserScript`. The keyboard steps go through the same clamp,
  so the rule is in C# and unit-tested.
- **Repeat send in the panel, timed by `TimeProvider`.** A loop with `Task.Delay(interval, Time, token)`. Stop and
  closing the panel cancel the token. `ManualTimeProvider` makes it testable without real waits.
- **File read with a hard cap.** `OpenReadStream(maxAllowedSize: 256 KB)` and a strict
  `UTF8Encoding(false, throwOnInvalidBytes: true)`. The content never reaches a log.

## Dependency Graph

```
Task 1: toast on send (existing dialog)
        │
Task 2: SendPanel replaces SendDialog
        │
Task 3: resize + stored width                 (highest risk: JS, early)
        │
Checkpoint A: panel shell reviewed
        │
        ├── Task 4: content type dropdown
        │       └── Task 5: load body from file      (the extension sets the type)
        │
        └── Task 6: Reply To, To, Reply To Session ID: model, service, MCP
                └── Task 7: the same three in the panel
        │
Checkpoint B: portal layout, without typed properties and repeat send
        │
Task 8: typed properties in the model and service (MCP still sends text)
        ├── Task 9: MCP sends numbers and booleans typed (breaking)
        └── Task 10: typed custom properties in the panel
                └── Task 11: repeat send
        │
Checkpoint C: feature complete
        │
Task 12: docs, screenshots, archive
        │
Checkpoint D: complete
```

The branches after Checkpoint A (4→5 and 6→7), and Tasks 9 and 10, are independent of each other. Every task leaves the
app working: Task 8 changes the property map's type without changing what goes on the wire.

## Task List

### Phase 1: Panel shell

- [x] Task 1: Toast confirms a send (S)
- [x] Task 2: SendPanel replaces the modal dialog (M)
- [x] Task 3: Resizable panel with stored width (M)

### Checkpoint A: Panel shell

- [x] All tests, format check and inspection pass
- [x] Browser: queue, session queue, subscription, topic page; drag and keyboard resize; light and dark
- [x] Maintainer review (continued with `/build auto`)

### Phase 2: Portal fields

- [x] Task 4: Content type dropdown with Other… (S)
- [x] Task 5: Load the body from a file (M)
- [x] Task 6: Reply To, To and Reply To Session ID in the model, service and MCP (M)
- [x] Task 7: Reply To, To and Reply To Session ID in the panel (S)

### Checkpoint B: Portal layout

- [x] All tests (integration included), format check and inspection pass: 950 tests
- [x] Browser: file load, content types, the new broker fields reach the emulator (peek shows them)
- [x] Maintainer review (continued with `/build auto`)

### Phase 3: Typed properties and repeat send

- [x] Task 8: Typed application properties in the model and service (M)
- [x] Task 9: MCP sends numbers and booleans typed, breaking (S)
- [x] Task 10: Typed custom properties in the panel (M)
- [x] Task 11: Repeat send (M)
- [x] Task 11b: Checkpoint C review: fit and copy the body, filter Browse by type, close dropdowns on resize (S)
- [x] Task 11c: Five-axis review rounds, every finding fixed (M)

### Checkpoint C: Feature complete

- [x] Spec success criteria 1 to 8 met
- [x] All tests, format check and inspection pass: 1021 tests
- [x] Maintainer review (Task 11c)

### Phase 4: Ship

- [x] Task 12: Feature page, README and screenshots, archive the board (S)

### Checkpoint D: Complete

- [x] Spec success criterion 9 met
- [ ] Release build from a fresh clone, all tests, format check, inspection
- [ ] Maintainer pushes and opens the pull request

## Risks and Mitigations

| Risk | Impact | Mitigation |
|---|---|---|
| `FluentProviders` does not render the toast provider by default | Low: no toast appears | Task 1 checks in the browser. If needed, add `<FluentToastProvider/>` or the option in `AddFluentUIComponents` |
| `FluentSelect` / `FluentInputFile` in 5.1.0 differ from the docs | Medium: rework in Tasks 4, 5 and 10 | Check the API in the installed XML docs first. Fall back to native `<select>` and `InputFile`, as the panel already uses native inputs |
| Pointer-drag resizing cannot be tested in bUnit | Medium: a regression goes unnoticed | The clamp and the stored width are in C# with unit tests. The drag is checked by hand in the browser (Playwright is available) |
| A typed `double` loses precision, or `long` overflows | Low | A whole number outside `long` goes to `double`, as the spec says. Tests cover the boundaries |
| The breaking MCP change surprises someone | Low: no users | Commit `feat(mcp)!:` with a `BREAKING CHANGE:` footer. `docs/mcp-server.md` describes the new types |
| Repeat send outlives the circuit | Low | The loop uses a token cancelled on Stop and on `Dispose`. At most 100 × 10 s |
| Log lines leak file content or property values | High | Trace-level log tests for the file load, typed properties and repeat send, as for the existing send |

## Open Questions

None. All decisions are in the spec.
