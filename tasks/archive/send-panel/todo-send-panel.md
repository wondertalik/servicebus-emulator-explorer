# Todo: Send panel

Spec: [`spec-send-panel.md`](spec-send-panel.md). Plan: [`plan-send-panel.md`](plan-send-panel.md).
One commit per reviewed task, on `feat/send-panel`. Every task ends with
`scripts/format-csharp.sh -p "ServiceBusEmulatorExplorer"`, `dotnet build ServiceBusEmulatorExplorer.slnx` and the tests
it names. Paths are under `src/ServiceBusEmulatorExplorer/` and `tests/ServiceBusEmulatorExplorer.*Tests/` unless they
are written in full. Sizes: S is 1–2 files, M is 3–5 files (tests not counted).

### Before Task 1: maintainer

- [x] Create `feat/send-panel` from `main` and switch to it (done by the agent at the maintainer's request).

### Phase 1: Panel shell

- [x] **Task 1: Toast confirms a send**
  - Outcome: `SendDialog.OnSent` now passes a `SendConfirmation` (title and text); both pages show it through
    `INotificationService.ShowSuccessToastAsync`. `FluentProviders` already renders the toast provider. The toast first
    covered the 44px header bar, so `VerticalOffset` is 56. Checked in a browser: a send to `orders` shows "Message
    sent / Sent a message to queue orders." below the bar, and the list reloads. 681 unit tests pass, inspection clean.
  - Learned: `INotificationService` cannot be substituted (NSubstitute fails on its internal `ProviderId` setter), so the
    tests render a real `FluentToastProvider` (`ExplorerComponentTest.RenderToasts`) and read the toast markup.
  - Description: today's send dialog stays. The pages confirm a send with a toast at the top right instead of the
    message bar, which proves the toast setup early and on its own.
  - Acceptance:
    - After a send from `Explorer` or `Topic`, a success toast shows "Message sent" (or "Message scheduled") and the
      text passed to `OnSent`. The text names only the target and the time.
    - The message bar no longer reports sends. It still reports purge, re-send and dead-letter.
    - Position `TopEnd`. Lifetime, pause on hover and dismiss are the library defaults.
  - Verify: bUnit page tests with `INotificationService` substituted (called once with the title and text; no message
    bar). Browser: the toast appears, which confirms that `FluentProviders` renders the toast provider.
  - Files: `Program.cs`, `Components/Pages/Explorer.razor`, `Components/Pages/Topic.razor`, page tests,
    `UnitTests/ExplorerComponentTest.cs`
  - Depends: none. Size: S.
  - Commit: `feat(send): confirm a send with a toast`

- [x] **Task 2: SendPanel replaces the modal dialog**
  - Outcome: `SendDialog` became `SendPanel` (`git mv`, so history follows), a `.side-panel.send-panel` of 44rem. The
    sections are native `<details>` (no JS). The body label is now "Message body", as in the portal. Both pages return
    focus to their Send button (`Id="send-button"`) after close or send. Checked in a browser: queue, session queue
    (Broker properties open, Session ID required), subscription (sends to its topic), topic page with its note, dark
    theme; 704px wide, focus on Content type, Escape closes and focus returns. 692 unit tests pass, inspection clean.
  - Learned: `FluentButton.FocusAsync` throws without an `Id`. Fluent's focus helper is not Blazor's
    `domWrapper.focus`, so `VerifyFocusAsyncInvoke` does not see it; the tests count invocations named "focus".
  - Description: the same fields and send logic, now in a non-modal panel on the right with the portal's order and
    sections.
  - Acceptance:
    - The Send button on a queue, a subscription (sends to its topic) and the topic page opens `SendPanel`, 44rem wide
      (never wider than the window), titled "Send messages to <target>", with the topic note. `SendDialog.razor` is
      removed.
    - Escape, × and Cancel close it. Focus goes to the first field on open and back to the Send button on close.
    - Order: content type (still a text field), body with byte counter, **Broker properties** (folded; open on a
      session queue), **Custom properties** (open, string rows as today), actions and refusal or error bar. The actions
      stay visible while the body scrolls. Time to live and scheduled time are behind **Set time to live** and **Set
      scheduled enqueue time**; an unticked field is not sent.
  - Verify: every existing send test passes in `SendPanelTests`, plus open, close and focus tests.
    `dotnet test tests/ServiceBusEmulatorExplorer.UnitTests --filter "FullyQualifiedName~Send"`.
  - Files: `Components/Shared/SendPanel.razor` (new, from `SendDialog.razor`, which is removed), `Explorer.razor`,
    `Topic.razor`, `wwwroot/app.css`, `UnitTests/Shared/SendPanelTests.cs` (from `SendDialogTests.cs`)
  - Depends: Task 1. Size: M.
  - Commit: `feat(send): open send as a side panel`

- [x] **Task 3: Resizable panel with stored width**
  - Outcome: `PanelWidth` (C#) holds the rule: 26rem to 90% of the window, 2rem arrow steps, stored as
    `explorer.sendPanelWidth`. The panel renders `--send-panel-width` in rem; `explorer.js` `trackResize` moves the same
    variable in px while dragging and reports the final width to `ResizedAsync`. The stylesheet repeats the limits, so a
    drag never shows a width the panel would not keep. Checked in a browser at 1440px: opens at 704px, drag to 1040px
    stored as 65, ArrowRight to 63, drag past either end stops at 1296px (90%) and 416px (26rem), the width survives a
    reload, a 380px window is filled and has no handle. 717 unit tests pass, inspection clean.
  - Description: a drag and keyboard handle on the panel's left edge. The width is clamped in C# and stored in local
    storage.
  - Acceptance:
    - The handle (`role="separator"`, `aria-orientation="vertical"`, `aria-valuenow`, can take focus) changes the width
      between 26rem and 90% of the window, by dragging and with the Left/Right arrow keys (2rem steps). On a window
      narrower than 26rem the panel fills it and has no handle.
    - The width is stored as `explorer.sendPanelWidth` and used on the next open. A value that is out of range is
      clamped; one that cannot be read gives 44rem.
    - The JS helper fails soft, like the rest of `explorer.js`.
  - Verify: unit tests for the clamp, the keyboard steps, and the read and write of the stored width (JS interop mocked
    in bUnit). Browser: drag, keyboard, reload keeps the width, narrow window.
  - Files: `wwwroot/explorer.js`, `Services/BrowserScript.cs`, `SendPanel.razor`, `wwwroot/app.css`, `SendPanelTests.cs`
  - Depends: Task 2. Size: M.
  - Commit: `feat(send): resize the send panel and keep its width`

### Checkpoint A: Panel shell

- [x] `dotnet test tests/ServiceBusEmulatorExplorer.UnitTests`, format check, `scripts/inspect-code.sh`
- [x] Browser against the maintainer's running stack (explorer from source): queue, session queue, subscription, topic
      page; drag and keyboard resize; light and dark
- [x] Maintainer review (continued with `/build auto`)

### Phase 2: Portal fields

- [x] **Task 4: Content type dropdown with Other…**
  - Outcome: a `FluentSelect` with the three types and Other…, which shows a "Custom content type" field; an empty one
    sends no content type. Body required and the JSON check follow the effective type. 7 new tests.
  - Acceptance:
    - A dropdown with `text/plain`, `application/xml`, `application/json` (default) and **Other…**, which shows a text
      field. An empty custom value sends no content type.
    - Body required and the JSON check follow the chosen or typed type, as today (`+json` included).
  - Verify: bUnit tests for each preset, for Other… with `application/cloudevents+json` (the JSON check applies), and
    for an empty custom value.
  - Files: `SendPanel.razor`, `SendPanelTests.cs`, `wwwroot/app.css` if needed
  - Depends: Checkpoint A. Size: S.
  - Commit: `feat(send): choose the content type from a list`

- [x] **Task 5: Load the body from a file**
  - Outcome: Blazor's `InputFile` inside a label drawn as a Browse button (the input stays in the tab order). The file
    is read through `OpenReadStream` capped at 256 KB and decoded as strict UTF-8; the warnings name the file, the logs
    do not. Checked in a browser with real files: a JSON file fills the body and sets the type, a 300 KB text file and
    a PNG are refused with the body kept, clearing keeps the body. 11 new tests.
  - Noticed, not changed: the body text area is not monospace and the browser still spell-checks it, although
    `send-body` asks for both (`.send-body` styles the Fluent host, not its inner text area). Older than this feature.
  - Acceptance:
    - **Browse** loads a UTF-8 file of at most 256 KB into the body, without its BOM. Its name is shown with a clear (×)
      button that clears only the name. `.json`, `.xml` and `.txt` set the content type; other extensions keep it.
    - A file over 256 KB, or one that is not valid UTF-8, is refused with the spec's warning, and the body is unchanged.
    - Neither the file name nor its content is logged at any level.
  - Verify: bUnit with `InputFileContent`: JSON file, a file with a BOM, `.csv` keeps the type, 256 KB + 1 byte is
    refused, invalid UTF-8 is refused, clear keeps the body. Trace-level log test.
  - Files: `SendPanel.razor`, `SendPanelTests.cs`, `wwwroot/app.css`
  - Depends: Task 4. Size: S.
  - Commit: `feat(send): load the message body from a file`

- [x] **Task 6: Reply To, To and Reply To Session ID in the model, service and MCP**
  - Outcome: the three fields go through `OutgoingMessage`, `WriteGuard.EncodedSize`, `MessageService` and
    `send_message`. The two existing round-trip integration tests now also send them and read them back through the
    fixture's own `ServiceBusClient` (the detail model and `peek_messages` carry `replyTo` and `to` but not
    `replyToSessionId`, and this task adds no result field). 22 send integration tests pass against the emulator.
  - Description: an end-to-end slice through MCP, tested against the emulator. The panel fields follow in Task 7.
  - Acceptance:
    - `OutgoingMessage` has `ReplyTo`, `To` and `ReplyToSessionId`. `MessageService` sends them, empty as not set.
      `WriteGuard.EncodedSize` counts them.
    - `send_message` takes optional `replyTo`, `to` and `replyToSessionId` with descriptions. `docs/mcp-server.md` lists
      them.
  - Verify: unit tests (mapping, size, tool passthrough, schema). Integration in `Messages/SendTests.cs` and
    `Mcp/SendMessageTests.cs`: send, then peek returns the three values.
    `dotnet test ServiceBusEmulatorExplorer.slnx --filter "FullyQualifiedName~Send"`.
  - Files: `Models/OutgoingMessage.cs`, `Services/MessageService.cs`, `Services/WriteGuard.cs`, `Mcp/WriteTools.cs`,
    `docs/mcp-server.md`
  - Depends: Checkpoint A. Size: M.
  - Commit: `feat(send): send reply to, to and reply-to session id`

- [x] **Task 7: Reply To, To and Reply To Session ID in the panel**
  - Outcome: Broker properties lists Correlation ID, Message ID, Reply To, Reply To Session ID, Label / Subject, To and
    (session queue) Session ID. Checked in a browser: a message sent with Reply To, Label / Subject and To shows all
    three in its detail. 4 new tests.
  - Acceptance:
    - Broker properties lists the spec's fields in order: Correlation ID, Message ID, Reply To, Reply To Session ID,
      Label / Subject, To, Session ID (session queue only), then the time to live and scheduled checkboxes.
    - The three new values reach `IMessageService.SendAsync`. Empty ones are not sent.
  - Verify: bUnit (the order of the labels; the values are passed to the substituted `IMessageService`).
  - Files: `SendPanel.razor`, `SendPanelTests.cs`
  - Depends: Task 6. Size: S.
  - Commit: `feat(send): reply to, to and reply-to session id in the panel`

### Checkpoint B: Portal layout

- [x] `dotnet test ServiceBusEmulatorExplorer.slnx` (950 tests), format check, `scripts/inspect-code.sh`
- [x] Browser: content types, file load, the new broker fields show in the message detail after a peek
- [x] Maintainer review (continued with `/build auto`)

### Phase 3: Typed properties and repeat send

- [x] **Task 8: Typed application properties in the model and service**
  - Outcome: `PropertyValue` (Parse, FromJson, Text, TryParseTime) and `PropertyType`. The ISO time check moved from
    `ToolArguments` into `PropertyValue.TryParseTime` so dates have one parser. The send integration test sends a long,
    a double, a bool and a date and reads each back with its CLR type. 785 unit tests, 53 send/resend integration tests.
  - Description: an internal change with no change on the wire. MCP still passes strings, so all existing tests stay
    as they are.
  - Acceptance:
    - `OutgoingMessage.ApplicationProperties` is `IReadOnlyDictionary<string, object>` holding only `string`, `long`,
      `double`, `bool` or `DateTimeOffset`. `MessageService` sends them typed. `EncodedSize` counts their invariant text.
    - `PropertyValue` parses text with a type (String, Number, Boolean, Date) and a `JsonElement` (string, whole number
      in range → `long`, other number → `double`, bool → `bool`; null, object or array refused). Each refusal names the
      key and the format, never the value.
    - `ToolArguments.Properties` still returns text for numbers and booleans (today's behaviour), as `object`.
  - Verify: unit tests for the parser (`long.MaxValue`, `1e20`, `-0.5`, `TRUE`, ISO dates with `Z` and an offset, a
    date without an offset refused), `EncodedSize` with typed values. Integration: a peek returns each type with its
    CLR type, sent through `MessageService`. All existing tests pass unchanged.
  - Files: `Models/OutgoingMessage.cs`, `Services/PropertyValue.cs` (new), `Services/MessageService.cs`,
    `Services/WriteGuard.cs`, `Mcp/ToolArguments.cs`
  - Depends: Checkpoint B. Size: M.
  - Commit: `refactor(send): carry application properties as typed values`

- [x] **Task 9: MCP sends numbers and booleans typed (breaking)**
  - Outcome: `ToolArguments.Properties` goes through `PropertyValue.FromJson`. Found and fixed a bug from Task 8: the
    conditional `TryGetInt64 ? whole : GetDouble()` widened every whole number to `double`; the parser tests now assert
    the exact CLR type (they passed before because Shouldly compares 42L and 42d as equal). Peek still shows a value
    with `Convert.ToString`, so a typed `bool` now reads `True` in `peek_messages` (the round-trip test was updated);
    changing the display format is not part of this feature. 132 MCP integration tests pass.
  - Acceptance:
    - `send_message` sends JSON numbers as `long`/`double` and booleans as `bool`, through `PropertyValue`. Strings stay
      strings.
    - `docs/mcp-server.md:211` describes the types and that this changed in 2.0.0.
    - `WriteToolsTests.cs:64` expects `2.5d` and `false` instead of `"2.5"` and `"False"`. That is this task's intent,
      not removing a failing test, and the commit message says so.
  - Verify: `dotnet test ServiceBusEmulatorExplorer.slnx --filter "FullyQualifiedName~Mcp"`. Integration: an MCP send
    peeks back with `long`, `double` and `bool`.
  - Files: `Mcp/ToolArguments.cs`, `docs/mcp-server.md`, `UnitTests/Mcp/WriteToolsTests.cs`,
    `IntegrationTests/Mcp/SendMessageTests.cs`
  - Depends: Task 8. Size: S.
  - Commit: `feat(mcp)!: send application property numbers and booleans typed`, with the footer
    `BREAKING CHANGE: send_message sends numbers and booleans in applicationProperties as long, double and bool, not as text.`

- [x] **Task 10: Typed custom properties in the panel**
  - Outcome: rows of Key, Type (String, Number, Boolean, Date) and Value under headings, a trash button labelled
    "Remove property <key>", and **+ Add custom property**. Values go through `PropertyValue.Parse` on Send. The Type
    column is 10rem because the Fluent dropdown draws its inner control at least 160px wide (its shadow DOM can't be
    styled), which first covered the Value field. Browser: a bad Number refused naming only the key, then sent with
    long, bool, DateTimeOffset and double (queue `orders`, message 81), light and dark checked. 10 new tests.
  - Acceptance:
    - **+ Add custom property** adds a row with Key, Type and Value under the headings, ending with a trash button
      labelled "Remove property <key>". Type: String (default), Number, Boolean, Date. Changing the type keeps the text.
    - On Send, a value that does not parse (or an empty Number, Boolean or Date) is refused through `PropertyValue`,
      naming the key and the format, never the value. A duplicate key is refused as today.
  - Verify: bUnit (each type reaches `SendAsync` with the right CLR type; refusals do not contain the value; a type
    change keeps the text). Trace-level log test.
  - Files: `SendPanel.razor`, `SendPanelTests.cs`, `wwwroot/app.css`
  - Depends: Task 8. Size: S.
  - Commit: `feat(send): give custom properties a type`

- [x] **Task 11: Repeat send**
  - Outcome: **Repeat send** with Number of messages and Interval between messages in ms side by side, progress
    "Sent n of N" and **Stop** in the footer, the duplicate-detection note when a message ID is set. The panel numbers
    each copy itself (a GUID per copy) when no ID is set. The toast titles come from the panel, so `Explorer.razor` and
    `Topic.razor` needed no change. Closing the panel mid-run ends it after the current send without a toast.
    Browser: 3 messages at 300 ms; 20 at 1000 ms stopped at 3, toast "Sent 3 of 20 messages to queue orders."
    (queue `orders`, messages 82–87). 14 new tests.
  - Acceptance:
    - **Repeat send** shows **Number of messages** (1–100, default 1) and **Interval between messages in ms** (0–10000,
      default 0) side by side. Out-of-range values are refused before the first send, naming the field. Each copy
      without a message ID gets its own GUID. With a message ID set, the duplicate-detection warning shows.
    - Progress "Sent n of N" and **Stop**. Stop and closing the panel cancel after the current send. At the end or on
      Stop, the panel closes and the toast says "Sent N messages…" or "Sent n of N messages…". A broker error stops the
      run, keeps the panel open, and shows the error with the count.
    - The guard checks once. With a scheduled time, every copy is scheduled for that time.
  - Verify: bUnit with `ManualTimeProvider`: N calls with distinct IDs, the interval waits, Stop, error with the count,
    out-of-range refusals, the warning. Trace-level log test.
  - Files: `SendPanel.razor`, `SendPanelTests.cs`, `Explorer.razor`, `Topic.razor` (toast title "Messages sent"),
    `wwwroot/app.css`
  - Depends: Task 10. Size: M.
  - Commit: `feat(send): send the same message several times`

- [x] **Task 11b: Checkpoint C review round**
  - Asked by the maintainer at Checkpoint C: a **Fit message body** switch and a **Copy** button under the body; the
    file picker filtered by the chosen content type; open dropdowns closed on a window resize. The blue line under an
    open dropdown is Fluent 2's focus indicator and stays.
  - Outcome: `FluentTextArea AutoResize` fits the body (Fluent 5 marks the switch's On/Off messages obsolete, so the
    panel shows its own On/Off text). `accept` on the `InputFile`. `BrowserScript.CloseDropdownsOnResizeAsync`, set up
    once by `MainLayout`, hides every open `fluent-listbox` popover on `resize` and when the resize handle is dragged.
    Browser: fit grows a 30-item JSON body from 242px to 2500px; Copy puts the exact body on the clipboard; Browse
    offers `.json`/`.txt`; an open dropdown closes on resize and opens again. 12 new tests.
  - Commit: `feat(send): fit and copy the body, filter Browse by type, close dropdowns on resize`
  - Then: opening the panel focused Content type, which drew its focus ring and blue underline at once. Focus now goes
    to the panel itself (`tabindex="-1"`, no outline). Browser: nothing outlined on open, Escape closes at once and
    returns focus to the Send button, Tab goes handle → close → content type. The Receive panel still focuses its
    count field on open. Commit: `fix(send): focus the panel, not its first field, when it opens`
  - Then: the Receive panel takes focus the same way (`tabindex="-1"` on its panel, `.side-panel:focus` without an
    outline for both). The Browse ring showed after a mouse click (the click focuses the hidden input, and
    `:focus-within` ignores how focus came) and was cut off on the right by the scrolling panel body: it now shows for
    keyboard focus only (`:has(input:focus-visible)`) and is drawn over the button's border. Browser: no ring after a
    click, a full ring after Shift+Tab; Receive opens focused on its panel and closes on Escape. Commit:
    `fix(ui): focus the receive panel itself, ring Browse for keyboard focus only`

- [x] **Task 11c: Five-axis review rounds**
  - The maintainer ran `/agent-skills:review` here and in a second session (the "reviewer"), then asked for every
    finding, optional ones included, to be fixed and reviewed again. Three rounds; the last found nothing.
  - Round 1 (both reviews):
    - Critical, found in the browser: a body over 32 KB typed or edited in the panel never reached the server (SignalR's
      default receive limit), so the server kept the old body. The hub now takes 6 × 256 KB + 64 KB. `fb66419`
    - A ticked schedule or time to live without a value sent anyway; refused now. `2f6d2cd`
    - A run stopped by an error left the page stale; it reloads when any message went out. × and Escape act as Stop
      during a run, a second Send click is ignored, and the size check looks at the first copy with its ID. `af1b421`
    - A failed file read showed the app's error bar, the same file could not be chosen again, and the property rows had
      no key. `415d910`. Nits: field order, refusal wording, two comments. `4dd2642`
    - Found in the browser while checking: Escape during a run reached nothing, because focus fell to the page body
      when Send was disabled. The panel takes focus as a send starts. `0c11b24`
    - Not confirmed: "the page reload waits for the toast". The list reloaded 149 ms after Send.
  - Round 2: the file input is replaced only after its read, and focus goes back to the panel after a load (`2d118f7`);
    a refused focus no longer reads as a failed send, focus returns to Send after an error, success has its own flag
    (`dad745d`); one owner for the JSON value check (`45cdbdb`, `bf8131d`); `SendAction` holds the Send button, the
    panel and the focus return for both pages (`2456ad8`).
  - Round 3: a stop in the moment before the first send confirmed a send that never happened (`fdb4fad`); keyed by the
    entity again, so another subscription of the same topic closes the panel (`ffe3bf8`).
  - Left by choice: the panel opens at 44rem and then takes the stored width; each copy of a run makes an admin call and
    opens a sender; the copy button is duplicated with the message detail panel; `PropertyValue.TryParseTime` also
    serves the MCP schedule; `SendPanelTests.cs` is over 1,000 lines.
  - Browser: 40 KB and 250 KB bodies arrive whole; Escape and × stop a run with "Sent 2 of 10 messages"; a 255 KB file
    loads whole and loads again after an edit; the topic page opens and closes the panel. 1056 tests.

### Checkpoint C: Feature complete

- [x] Spec success criteria 1–8 met
- [x] `dotnet test ServiceBusEmulatorExplorer.slnx` (1021 tests), format check, `scripts/inspect-code.sh`
- [x] Maintainer review (five-axis review rounds, Task 11c)

### Phase 4: Ship

- [x] **Task 12: Feature page, README and screenshots, archive the board**
  - Acceptance:
    - `docs/features/send.md` describes the panel, resizing, content types, file load, broker and typed properties,
      repeat send, the toast and the MCP types (with the 2.0.0 change).
    - `README.md` shows `docs/images/send-panel.png` and `send-panel-dark.png` (1440x900, sample entities, invented
      data), the old `send-dialog*.png` are removed, and the size bullet says "send panel". `site/index.html` changes
      only if it mentions the dialog.
    - The board moves to `tasks/archive/send-panel/`.
  - Verify: `grep -rn "send-dialog\|send dialog" README.md docs/features site` returns nothing. Screenshots are checked
    by eye.
  - Files: `docs/features/send.md`, `README.md`, `docs/images/*`, `tasks/*-send-panel.md`
  - Depends: Checkpoint C. Size: S.
  - Commit: `docs: describe the send panel`
  - Outcome: `docs/features/send.md` rewritten for the panel, including the hub limit and the review decisions; the
    features index, README (screenshot, size bullet, Send bullet) and `site/index.html` (screenshot, feature line)
    updated. Screenshots taken on an isolated compose stack (own project name and ports, `--env-file /dev/null`, taken
    down with its volumes) with nine invented orders; the body is loaded from an invented `order-41060.json`.

### Checkpoint D: Complete

- [x] Spec success criterion 9 met
- [ ] `dotnet build ServiceBusEmulatorExplorer.slnx --configuration Release` from a fresh clone, all tests, format
      check, inspection
- [ ] Maintainer pushes and opens the pull request
