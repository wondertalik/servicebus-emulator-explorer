# Tasks: Message detail panel at the bottom

Spec: [spec.md](spec.md). Plan: [plan.md](plan.md). Paths are under `src/ServiceBusEmulatorExplorer/` and
`tests/ServiceBusEmulatorExplorer.UnitTests/` unless they start elsewhere.

Every task ends with format, build and the unit tests (see "Working rules" in the plan).

## Phase 1: Layout

- [x] **Task 1: The detail panel sits under the list** (M) — done 2026-12-18; formatted through the IDE, because `scripts/format-csharp.sh` cannot start its tool on this machine
  - Does: `MessageDetailPanel` is always rendered below the tabs, over the full width, pinned to the bottom at about
    40% of the window. Without a message it shows "Select a message to see its details." The two-column rule goes.
    Rows still open through the sequence-number link, and Close stays until task 5, when unchecking closes in
    both modes.
  - Acceptance:
    - No detail panel on the right at any width; the list is never hidden under the panel.
    - Placeholder without `?message=`; loading, error and "no longer here" states as before.
    - Works in Peek mode and Receive mode, light and dark.
  - Verify: `dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~MessageDetailPanel|FullyQualifiedName~ExplorerPage"`;
    browser check at 1440x900 and a narrow window, short and long list.
  - Depends on: none
  - Files: `Components/Pages/Explorer.razor`, `Components/Shared/MessageDetailPanel.razor`, `wwwroot/app.css`,
    `Shared/MessageDetailPanelTests.cs`, `Pages/ExplorerPageTests.cs`

### Checkpoint 1
- [x] Unit tests pass, `scripts/inspect-code.sh` clean
- [x] Reviewed in the browser by the maintainer

## Phase 2: Selection

- [x] **Task 2: A row click opens the message (Peek mode)** (M) — done 2026-12-18. Known limit: the grid builds its rows again on every render (also before this change), so after Enter the keyboard focus leaves the row
  - Does: adds `MessageSelection` with the row-click rule. In `MessageGrid` a click or Enter/Space on a row opens the
    message, checks that row if it has a checkbox and unchecks all others; the sequence number becomes plain text;
    checked rows and the shown row are highlighted. Starts with a bUnit test that proves the grid's row-click and
    row-key callbacks in 5.1.0 (plan, decision 5).
  - Acceptance:
    - `Row_click_opens_the_message_and_checks_only_that_row`, `Row_without_checkbox_opens_but_checks_nothing`,
      `Enter_on_a_row_opens_it`, `Read_only_grid_has_no_checkboxes_and_rows_open` pass.
    - A click on a checkbox does not count as a row click.
    - `?message=` follows as before; opening a URL checks nothing.
  - Verify: `dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~MessageSelection|FullyQualifiedName~MessageGrid|FullyQualifiedName~Explorer"`
  - Depends on: 1
  - Files: `Services/MessageSelection.cs`, `Components/Shared/MessageGrid.razor`, `wwwroot/app.css`,
    `Services/MessageSelectionTests.cs`, `Shared/MessageGridTests.cs`, `Pages/ExplorerActionTests.cs`,
    `Pages/ExplorerPageTests.cs` (the last two: click target only)

- [x] **Task 3: Several checked rows show the count (Peek mode)** (M) — done 2026-12-18
  - Does: a checkbox click changes only its row. The grid reports checked rows and the row to open in one event; the
    page shows "Selected {n} messages. Select one message to see its details." for two or more, the one message for
    exactly one, the placeholder for none, and keeps `?message=` only while one message is shown. An action's reload
    clears the ticks and closes the message.
  - Acceptance:
    - `Checkbox_click_keeps_the_other_rows_checked`, `Two_checked_rows_show_the_selected_count_instead_of_a_message`,
      `Unchecking_down_to_one_row_shows_that_message`, `Unchecking_the_last_row_shows_the_placeholder` pass.
    - Rows checked on an earlier page count; the action counts ("Dead-letter selected (3)") are unchanged.
    - Back, a tab change and a reload of the page never show a message that the checked rows contradict.
  - Verify: `dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~MessageSelection|FullyQualifiedName~Explorer"`
  - Depends on: 2
  - Files: `Services/MessageSelection.cs`, `Components/Shared/MessageGrid.razor`, `Components/Pages/Explorer.razor`,
    `Components/Shared/MessageDetailPanel.razor`, `Services/MessageSelectionTests.cs`, `Pages/ExplorerPageTests.cs`

- [x] **Task 4: Select all (Peek mode)** (S) — done 2026-12-18
  - Does: a header checkbox "Select all messages" checks or unchecks every row of the page shown that has a checkbox.
  - Acceptance:
    - `Select_all_checks_every_checkable_row_of_the_page`, `Select_all_of_several_rows_shows_the_selected_count` pass.
    - Shown as checked only when all such rows are checked; disabled when the page has none; rows of an earlier page
      are left alone.
  - Verify: `dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~MessageSelection|FullyQualifiedName~MessageGrid"`
  - Depends on: 3
  - Files: `Services/MessageSelection.cs`, `Components/Shared/MessageGrid.razor`, `Services/MessageSelectionTests.cs`,
    `Shared/MessageGridTests.cs`

- [x] **Task 5: The same in Receive mode** (M) — done 2026-12-18; not tried in a browser, because a receive changes delivery counts in the emulator that was running
  - Does: the Close button and `OnClose` go, now that unchecking closes in both modes (their tests close by
    unchecking). `ReceivedGrid` and `ReceiveView` use `MessageSelection`: row click, checkbox, select-all (Locked rows
    only), the count note, no link button. A settled row still opens on a click.
  - Acceptance:
    - The grid tests of tasks 2 to 4 have their Receive mode twins and pass.
    - Complete, Abandon and Dead-letter act on exactly the checked rows; a row that stops being Locked loses its tick.
  - Verify: `dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~ReceiveView|FullyQualifiedName~ExplorerReceiveMode"`
  - Depends on: 4
  - Files: `Components/Shared/ReceivedGrid.razor`, `Components/Shared/ReceiveView.razor`,
    `Components/Pages/Explorer.razor`, `Shared/ReceiveViewTests.cs`, `Pages/ExplorerReceiveModeTests.cs`

### Checkpoint 2
- [x] Unit tests pass, `scripts/inspect-code.sh` clean
- [ ] Spec "Rows and checkboxes" checked by hand on a queue and a subscription, both tabs, both modes, and with the
      keyboard only
- [x] Reviewed by the maintainer

## Phase 3: Panel

- [x] **Task 6: Message Body and Message Properties tabs** (S) — done 2026-12-18
  - Does: the panel header gets the two tabs; the body moves to the first, the three property groups to the second,
    side by side on a wide window.
  - Acceptance:
    - The chosen tab stays when another message opens; the note and the placeholder show on either tab.
    - Property content and the time-to-live wording are unchanged.
  - Verify: `dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~MessageDetailPanel"`
  - Depends on: 1
  - Files: `Components/Shared/MessageDetailPanel.razor`, `wwwroot/app.css`, `Shared/MessageDetailPanelTests.cs`

- [x] **Task 7: Fit message body** (S) — done 2026-12-18; browser check with a small real body and a big text put into the box by script (layout only), not with a real 200 KB message
  - Does: the switch with its On/Off text on the Body tab. Off: the body box fills the pinned panel and scrolls
    inside. On: the box is as tall as the body and the panel takes its content's height, so the page scrolls for a
    big body. Long lines wrap in both states.
  - Acceptance:
    - Off every time the page opens; hidden with the note, the placeholder and on the Properties tab.
    - Nothing scrolls sideways; "Show all" for a body over 64 KB still works in both states.
  - Verify: panel tests as in task 6; browser check with a 1 KB and a 200 KB body.
  - Depends on: 6
  - Files: `Components/Shared/MessageDetailPanel.razor`, `wwwroot/app.css`, `Shared/MessageDetailPanelTests.cs`

- [x] **Task 8: Collapse and restore** (S) — done 2026-12-18
  - Does: the chevron collapses the panel to its header and opens it again; the state is stored as
    `explorer.detail-collapsed` through `UiSettings`.
  - Acceptance:
    - `aria-expanded` and the titles "Hide the message" / "Show the message".
    - Survives a reload; opening a message does not expand a collapsed panel; a damaged stored value means open.
  - Verify: `dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~MessageDetailPanel|FullyQualifiedName~UiSettings|FullyQualifiedName~SettingsPanel"`
  - Depends on: 6
  - Files: `Services/UiSettings.cs`, `Components/Shared/MessageDetailPanel.razor`, `wwwroot/app.css`,
    `Shared/MessageDetailPanelTests.cs`, the test file that covers `UiSettings`

- [x] **Task 9: Copy on the Properties tab** (M) — done 2026-12-18; `Sequence number` and `Delivery count` are JSON numbers, a dead-letter without a source has `Source: null`, `Expires` is the time the tab shows (also by the entity default) or `null`
  - Does: adds `MessagePropertiesJson`; Copy on the Properties tab puts the indented JSON (`deadLetter` when present,
    `system`, `application`) on the clipboard. Copy on the Body tab stays as it is.
  - Acceptance:
    - Names as the tab shows them, times ISO 8601 in UTC whatever the Time setting, `null` for a missing value.
    - "Copied" / "Copy is not available on this address" as for the body; no button with the note or the placeholder.
    - The Trace-level test proves no property value reaches a log line.
  - Verify: `dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~MessagePropertiesJson|FullyQualifiedName~MessageDetailPanel"`
  - Depends on: 6
  - Files: `Services/MessagePropertiesJson.cs`, `Components/Shared/MessageDetailPanel.razor`,
    `Services/MessagePropertiesJsonTests.cs`, `Shared/MessageDetailPanelTests.cs`

### Checkpoint 3
- [x] `dotnet test ServiceBusEmulatorExplorer.slnx` passes (1139 tests, 2026-12-18); format check and `scripts/inspect-code.sh` clean
- [x] Success criteria 1 to 5 of the spec checked in the browser, light and dark — on the sample `orders` queue; a subscription and a narrow window were not opened after task 1
- [x] Reviewed by the maintainer

## Phase 4: Ship

- [x] **Task 10: Feature pages, README, project page and screenshots** (M) — done 2026-12-18; screenshots from a throwaway emulator stack with invented orders; `dead-letter-dialog` retaken too, because the grid shows behind it
  - Does: rewrites "Detail panel" and "Copy" in `docs/features/message-explorer.md` and the row sentence in
    `docs/features/receive-mode.md`; updates the README text and the alt texts in `README.md` and `site/index.html`;
    retakes the screenshots that show the old page (`queue-message-detail`, `dead-letter-reason`, `receive-mode`, and
    `send-panel` if the grid behind it shows), light and dark, 1440x900, invented data.
  - Acceptance:
    - No page describes a right-hand panel, a Close button or a sequence-number link.
    - `explorer.detail-collapsed` is listed with the stored settings.
  - Verify: `scripts/preview-site.sh`; read the pages against the running app.
  - Depends on: 9. Sample messages for the screenshots are agreed; invented data only
  - Files: `docs/features/message-explorer.md`, `docs/features/receive-mode.md`, `README.md`, `site/index.html`,
    `docs/images/*.png`

- [x] **Task 11: Archive the board** (XS) — done on 2026-12-19, after the maintainer said the feature has
  shipped; earlier: — moved on 2026-12-18 and moved back on 2026-12-19: the board is archived
  when the maintainer says the feature has shipped, not when the tasks are done
  - Does: moves `spec.md`, `plan.md` and `todo.md` to `tasks/archive/message-detail-panel/`.
  - Acceptance: `tasks/` holds only `archive/`; links in the moved files still resolve.
  - Verify: `ls tasks tasks/archive/message-detail-panel`
  - Depends on: 10, and the maintainer's word that the feature has shipped
  - Files: the three board files

## Phase 5: After the reviews

Work after task 10, from three reviews of the branch and from the maintainer's requests. One commit per line. The
current behaviour is in `docs/features/message-explorer.md`; where a line changes what a task above says, it says so.

### First review (2026-12-18)

- [x] The address names the open message again after a switch back to a tab with one checked row (`659109a`)
- [x] One list of system properties and one expiry rule for the tab and the JSON copy:
      `Services/MessageSystemProperties.cs` (`2688ec5`)
- [x] Space opens a focused row. Changes task 2: the grid's own handling opens a row on Enter, the key handler of
      task 2 never knew the focused row in a browser and is gone, and Space is turned into a click by
      `wwwroot/explorer.js`. Keys on the select-all checkbox stay on it (`37194b1`)
- [x] "Copied" stays on the tab it was said on (`e5d3b23`)
- [x] The arrow keys, Home and End choose a panel tab; only the chosen tab is a tab stop (`b11b103`)
- [x] A received row opened without a checkbox is forgotten when its row is gone (`b800dc2`)
- [x] The page owns one `MessageSelection` per tab and hands it to `MessageGrid`, as Receive mode does; `_checked` and
      `_checkedMain` are gone (`c1cb521`)
- [x] The words of an action's result are in `Services/ActionText.cs` (`8095daf`)
- [x] A panel stored as collapsed is drawn collapsed from the first paint (`b379d05`)
- [x] The checkbox column has one inset for header and rows instead of a 16px offset (`407fa35`)
- [x] The feature page names 2.1.0 as the release (`de2088a`) — a reading of the commits on the branch; the
      maintainer sets the real number at release

### Maintainer's requests (2026-12-19)

- [x] No panel and no divider under an empty list, and space above "No messages." Changes task 1: the panel shows
      only while the shown list has rows (in Receive mode: received rows), while rows of an earlier page are checked,
      or when the address names a message (`eb8134e`, `3bac99e`)

### Second review (2026-12-19)

- [x] The tab keys are handled in `wwwroot/explorer.js`, so Home and End no longer also scroll the page (`4b8f9a4`)
- [x] The panel stays rendered and is hidden under an empty list, so it keeps its chosen tab and Fit (`5f68791`)
- [x] The JSON copy fails for a value type it has no form for instead of writing `null` (`f9f471c`)
- [x] Tests for the row counts and for the grid markup the stylesheet selects (`3d92067`)
- [x] A held Space opens the row once (`56cae46`)
- [x] `ReceivedSelection` is `ReceivedListState`, with the callback `OnListStateChanged` (`a45fa1c`)
- [x] The explorer page asks for the key listener, not the layout (`d04cad9`)

### Third review (2026-12-19)

- [x] Both selections are cleared at once when the lists reload. `3e17002` had removed that clear as a double one,
      which left removed rows checked on the second tab while the first one peeked (`8ea7e08`, with a test that fails
      without it)
- [x] The count-note test peeks a real empty page; two comments corrected (`dacce7b`)

### Outside review (2026-12-19)

- [x] An address restored by Back or Forward wins over the checked rows: the rows of that tab are unchecked when the
      address names another message, or none. Completes the third acceptance line of task 3
- [x] A copy that the browser answers after the tab or the message changed says nothing, and its trace line names
      the message that was copied

### Fourth review (2026-12-19)

- [x] An address the page asked for itself is not taken for one restored from history: the browser tells of it
      later, and a row clicked in between stayed open but lost its tick
- [x] The README's list of what CI runs has the script module tests
- [x] A test pins `.detail-tabs [role=tab]`, by which `wwwroot/explorer.js` finds the panel's tabs

### Checkpoint 4
- [x] `dotnet test ServiceBusEmulatorExplorer.slnx` passes (1168 tests, 2026-12-19); format check and
      `scripts/inspect-code.sh` clean
- [x] Checked in the browser on the sample `orders` queue: Space on a row, the tab keys, the collapsed first paint,
      the checkbox alignment, the empty list in dark mode
- [x] Checked in the browser on 2026-12-19, on the queue `orders` (two messages) and the subscription `all` of
      `events` (one message), in Peek mode and in Receive mode (PeekLock, released by Abandon): row click, checkbox,
      select-all, the count note (queue only), Space on a row with the key held, the tab keys, Copy on both tabs,
      the address after a tab switch, Back and Forward, two rows clicked in the same instant, the empty list in both
      modes, a settled row. The test messages were sent with the maintainer's word and are still there
- [x] Also checked in the browser on 2026-12-19: the panel keeps its chosen tab and Fit across an empty tab; Enter
      on a row opens it (the focus then leaves the row, the known limit of task 2); windows 900, 600 and 390 wide
- [x] Found at 390 wide and fixed: the grid's header cells were drawn over the pinned panel when the list scrolled
      under it; the panel now has a z-index above them
- [x] The pinned panel is lower than 40% in a low window (down to 12rem), and in a window narrower than 45rem or
      lower than 44rem it is not pinned and its header wraps. Changes task 1: pinned at 40%, the panel covered the
      first rows in a window lower than about 760px, and at 390 wide Copy and the chevron were out of view. A first
      version unpinned below 50rem of height, which took the pinned panel from common laptops; the fifth review
      replaced it. Checked in the browser from 390x780 to 1920x950; at 390 wide the header takes three rows
- [x] Not part of this feature, fixed on the maintainer's word: in a narrow window the connection badge ran into
      the links of the top bar; below 45rem the bar now shows the app's mark without its name. Still overlaps at
      320 wide
- [x] Fifth review (2026-12-19): the finding above; its suggestion about an own navigation that gets no answer was
      withdrawn, because the page navigates only to an address that differs from the current one
- [x] Second outside review (2026-12-19): a click in the list is compared with the address the browser is on its
      way to, not the one it last told of, so a row unchecked (or a row clicked after a tab switch) before the
      answer still sets the address; and "Copied" is cleared when another message opens
- [x] Reviewed by the maintainer

## Open

- [x] A test for the keys in `wwwroot/explorer.js`: `tests/explorer-js/keys.test.mjs`, run by Node's own runner
      against a stand-in page, with a step in `build-and-test.yml` (approved by the maintainer on 2026-12-19)
- [ ] The by-hand check of checkpoint 2: done by script for a queue and a subscription in both modes (checkpoint 4);
      the Dead-letter tab had no messages, and of the keys only Space and the tab keys were tried
- [x] The five screenshots that show the explorer page were retaken on 2026-12-19 (`queue-message-detail`,
      `dead-letter-reason`, `dead-letter-dialog`, `receive-mode`, `send-panel`, light and dark, 1440x900), from a
      throwaway emulator stack with the same invented orders; the alt texts still describe them

## Shipped

On 2026-12-19 the maintainer checked the feature locally and said that it has shipped (pull request 38, all checks
passing). The reviews by the maintainer are ticked on that word. The two by-hand checks left open above stay as they
are written: what was checked by script is listed there. The board is closed and is not updated any more; the current
behaviour is on the feature pages in `docs/features/`.
