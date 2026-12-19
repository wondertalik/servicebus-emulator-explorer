# Implementation plan: Message detail panel at the bottom

Spec: [spec.md](spec.md). Task list: [todo.md](todo.md). Status: approved 2026-12-18.

## Overview

The explorer page gets a detail panel under the message list instead of beside it, rows that open on a click, a
select-all checkbox, and a panel with two tabs, a Fit switch, Copy per tab and a collapse chevron. The change is in
the UI only: four components, one stylesheet, one stored setting and two small new classes. No service, MCP tool or
package changes.

## What depends on what

```
MessageSelection (pure rule: checked rows + opened row -> what the panel shows)
    ├── MessageGrid   (Peek mode)  ─┐
    └── ReceiveView / ReceivedGrid ─┼─> Explorer.razor (URL, which message, note or placeholder)
                                    │        │
Bottom layout (CSS, Explorer.razor) ┘        └─> MessageDetailPanel
                                                   ├── tabs
                                                   ├── Fit switch            (needs the layout)
                                                   ├── collapse  <── UiSettings.DetailCollapsed
                                                   └── Copy properties <── MessagePropertiesJson (pure)
Docs and screenshots <── everything
```

The layout comes first because every later task is checked in it. Selection comes second because it carries the
most risk (the grid's row events). The panel's own features are independent of each other and of selection.

## Decisions

1. **Who owns what.** A grid owns its checked rows, as today. The page owns the open message through `?message=`, as
   today. After every user gesture the grid raises one event with its checked sequence numbers and the row to open
   (or none); the page then sets or removes `?message=`. The URL is written only in answer to a grid event, so the two
   cannot loop.
2. **One rule, one class.** `Services/MessageSelection.cs` holds the checked set and the three gestures (row click,
   checkbox, select-all on a page) and answers "what does the panel show": nothing, one message, or a count. Both
   grids use it, and it is unit-tested without a component.
3. **What the page shows** is derived per render from the shown tab: two or more checked rows give the note; exactly
   one gives that row's message; none gives the message in the URL, or the placeholder.
4. **After an action** (dead-letter, re-send, complete, abandon) the grid reloads without ticks, as today, and the
   open message closes too: it would otherwise read "Message {n} is no longer here" for a message the user just
   moved. Confirmed by the maintainer and written into the spec.
5. **Grid mechanics.** Our rules differ from Fluent's `SelectColumn` (its row click toggles, ours selects only that
   row; ours has rows without a checkbox), so the select column stays a `TemplateColumn` with a plain checkbox, plus a
   header checkbox. The row click uses the grid's row-click callback; the checkbox stops the click from reaching the
   row. The 5.1.0 documentation confirms `SelectColumn`, its Enter-to-select and the `[row-selected]` highlight, but I
   did not find `OnRowClick`, `RowClass` and a row key event stated for 5.1.0: task 2 starts by proving them in a
   bUnit test, and falls back to click and key handlers on the cell content if one is missing.
6. **Pinned panel without a height script.** The page content becomes a column at least as tall as the window; the
   panel is `position: sticky; bottom: 0` with a height of about 40% of the window, pushed down by an auto margin when
   the list is short. With Fit on, the panel drops the fixed height and the stickiness and takes its content's
   height, so the page scrolls. No JavaScript.
7. **Stored state.** Collapsed goes to `UiSettings` as `detail-collapsed` (`explorer.detail-collapsed` in local
   storage). Fit and the chosen tab are component state and reset when the page opens.
8. **Properties JSON** is built by `Services/MessagePropertiesJson.cs` from `MessageDetail` and the entity's default
   time to live, with the names the tab shows. The panel's list of system properties moves there so that the tab and
   the copy cannot drift apart.

## Working rules

- A feature branch is needed before the first commit (`CLAUDE.md`: never commit on `main`, never switch branches).
  Until the maintainer creates one, tasks stay uncommitted.
- One commit per reviewed task. Each task ends with: `scripts/format-csharp.sh -p "ServiceBusEmulatorExplorer"`,
  `dotnet build ServiceBusEmulatorExplorer.slnx`, `dotnet test tests/ServiceBusEmulatorExplorer.UnitTests`.
  `scripts/inspect-code.sh` runs at every checkpoint.
- Tests are written first for the two pure classes and for every behaviour rule of the spec.
- Existing tests that click `.link-button` (ExplorerActionTests 15 places, ReceiveViewTests 5, ExplorerPageTests 2,
  MessageGridTests 1, MessageDetailPanelTests 3) are rewritten in the task that changes what they click; none is
  removed.

## Phases

### Phase 1: Layout

- Task 1: The detail panel sits under the list

Checkpoint 1: the page works as before, only the panel is at the bottom. Review in the browser before selection.

### Phase 2: Selection

- Task 2: A row click opens the message (Peek mode)
- Task 3: Several checked rows show the count (Peek mode)
- Task 4: Select all (Peek mode)
- Task 5: The same in Receive mode

Checkpoint 2: spec section "Rows and checkboxes" holds on both tabs and in both modes; action buttons act on the
checked rows.

### Phase 3: Panel

- Task 6: Message Body and Message Properties tabs
- Task 7: Fit message body
- Task 8: Collapse and restore
- Task 9: Copy on the Properties tab

Tasks 6 to 9 touch the same component, so they run in this order, not in parallel.

Checkpoint 3: every success criterion of the spec except the documentation.

### Phase 4: Ship

- Task 10: Feature pages, README, project page and screenshots
- Task 11: Archive the board, once the maintainer says the feature has shipped

## Risks

| Risk | Impact | Mitigation |
|---|---|---|
| The grid in 5.1.0 has no row-click or row-key callback, or it also fires for the checkbox | Medium | Proven first in task 2; fallback is handlers on the cell content and a focusable row |
| Fluent's tab and grid styles fight the sticky panel (overflow on a parent stops `sticky`) | Medium | Task 1 is only layout and is reviewed in the browser at checkpoint 1; fallback is a fixed-height flex column with the list scrolling inside |
| The URL and the checked rows disagree after Back, a tab change or a reload | Medium | Decision 1 and 3: the panel is derived, never stored; page tests for each case |
| Rewriting about 25 test clicks hides a regression | Medium | Rewritten tests keep their names and assertions; only the click target changes |
| Screenshots need sample messages in the emulator, which is a write | Low | The maintainer agreed (2026-12-18) to sample messages being sent for the screenshots; invented data only |

## Open questions

None. Settled on 2026-12-18: the open message closes after an action; sample messages may be sent for the
screenshots; the board is `tasks/spec.md`, `plan.md` and `todo.md` and moves to `tasks/archive/message-detail-panel/`
when the feature ships.
