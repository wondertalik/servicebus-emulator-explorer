# Entity lists

The navigation bar, the Queues and Topics lists, the topic page, how messages are counted, and the entity properties.
Released in 1.0.0; the bar, the split lists and the count links came in 1.1.0.

## Navigation bar

- One row, left to right: logo, product name, **Queues (n)**, **Topics (n)**; on the right the connection badge and
  the Settings button (see [Message explorer](message-explorer.md#settings)). No Home button and no breadcrumbs.
- Logo and name link to `/`. Queues and Topics are links to `/queues` and `/topics`, not tabs. The one that matches
  the page is marked current, also below it: `/queues/{queue}` marks Queues, `/topics/{topic}` and a subscription mark
  Topics.
- A subscription explorer has one small link to its topic ("Topic {topic}") above the heading, because the bar cannot
  reach the topic.
- The numbers are entity counts from the admin API, read when the app opens and on every Refresh and auto-refresh of
  a list page. A scoped state shares them between the bar and the lists, so the lists are read once. While unknown, or
  when the emulator is unreachable, the labels have no number.
- The connection badge follows readiness: Connected, Degraded or Unreachable, with the reason on hover (see
  [Health and container](health-and-container.md)).
- The bar stays one row at 1024 px.
- In a window narrower than 45rem the bar shows only the mark of the app, not its name (the name stays for screen
  readers), so the links and the connection badge do not run into each other. This holds down to 390 px.

## Queues and Topics lists

| URL | Shows |
|---|---|
| `/`, `/queues` | Queues |
| `/topics` | Topics |

- No page heading; the browser title is "Queues" or "Topics". One toolbar row directly above the grid: name filter
  (case-insensitive contains, kept in the URL as `?filter=`), Refresh, auto-refresh toggle (off by default, interval
  `EXPLORER_REFRESH_SECONDS`), and the namespace name as secondary text at the end (left out when it cannot be read).
- At 1440x900 the first queue row starts at most 120 px below the top of the window. The column header stays visible
  while the grid scrolls.
- Queues grid: name, status, total, active, dead-letter, scheduled, max size (MB), requires session.
- Topics grid: name, status, subscription count, max size (MB). No scheduled column: the emulator reports 0 and a
  topic cannot be peeked. The subscription count is computed by listing subscriptions; the emulator's
  `SubscriptionCount` is always 0.
- Columns sort; lists are loaded in full and filtered and sorted in memory (the emulator allows at most 50 queues and
  topics, and 50 subscriptions per topic).
- In every grid the name column takes the remaining width and wraps; numeric columns have fixed widths; the full name
  is also in the cell's title.
- A queue opens its explorer; a topic opens its topic page.

## Topic page (`/topics/{topic}`)

- Subscriptions grid: name, status, total, active, dead-letter, max delivery count, requires session.
- Expanding a subscription shows its rules: name, filter type and expression, action.
- A subscription opens its explorer.

## Count links

- Queues list: Total and Active link to the queue's Messages tab, Dead-letter to its Dead-letter tab, Scheduled to the
  Messages tab (scheduled messages are listed there; there is no Scheduled tab).
- Topic page: the same for a subscription's Total, Active and Dead-letter.
- A count of 0 is plain text. A capped count (`1000+`) is a link.
- The accessible name says where the link goes, for example "3 dead letters of orders".

## Message counts

Emulator 2.0.1's admin API returns 0 for queue counts and for a subscription's active and dead-letter counts, so the
explorer counts by peeking. Admin runtime counts are not shown anywhere.

- Active and scheduled: peek through the entity and count by state; deferred messages count as active. Dead-letter:
  peek through the dead-letter sub-queue. Total is the sum.
- Peeking is read-only, works on session-enabled entities, and runs over the single AMQP connection, one entity at a
  time.
- Counting stops at 1000 messages per sub-queue and shows `1000+`. When the main sub-queue is capped, active,
  scheduled and total are lower bounds and show a `+` (for example `990+`, `10+`, total `1005+`).
- The same counts are used on the lists, the topic page, the explorer tabs, the purge confirmation and
  `list_entities`.

## Entity properties

A read-only Properties section on the queue explorer, the subscription explorer and the topic page.

- Queue and subscription: status, lock duration, max delivery count, default message time to live, dead-lettering on
  message expiration, requires session, forward to, forward dead-lettered messages to.
- Queue and topic: max size (MB), requires duplicate detection, duplicate detection history window.
- Values come from the SDK admin client only, never from the emulator's config file. The section says it shows what
  the emulator reports, which can differ from the file: with duplicate detection off, emulator 2.0.1 reports a window
  of 00:10:00 whatever the file says; with it on, the configured window.
- Durations as in the message panel (`00:01:00`); an empty forward target is a dash. No editing.
