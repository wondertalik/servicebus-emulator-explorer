# Emulator limits

The explorer is built around what the Service Bus emulator (2.0.1) can and cannot do. The README repeats the ones a
user notices.

| Emulator limit | Effect on the explorer |
|---|---|
| 10 concurrent connections to the namespace, shared by every client | Exactly one AMQP connection for the whole process; the README says it uses one of the ten |
| AMQP over TCP only; no WebSockets, no JMS | `TransportType = AmqpTcp` set explicitly (a unit test asserts it); no transport setting. The explorer must reach the AMQP port directly, and the UI is server-side because a browser cannot open that connection |
| Admin API reports 0 for message counts, and 0 for a topic's subscription count | Counts by peeking, capped at 1000 per sub-queue; subscriptions are counted by listing them. See [entity lists](entity-lists.md#message-counts) |
| Message size 256 KB, no large messages | Send refuses a larger message before calling the broker |
| Time to live at most 1 hour | Send refuses more; queues empty themselves, or dead-letter on expiration |
| Expiry is a sweep every 30 to 40 seconds | An expired message can take that long to appear on the Dead-letter tab |
| Nothing persists across a restart; entities come from the config file at every start | The explorer never manages entities |
| 1 namespace; 50 queues and topics; 50 subscriptions per topic | Lists are loaded in full, filtered and sorted in memory; no server paging. The integration-test fixture is at the 50 limit, so new tests reuse its entities |
| Queue or topic size 100 MB | Max size shows what the admin API reports |
| No partitioned entities | No partitioning column |
| Duplicate detection works and drops silently: a second message with the same ID inside the window is accepted and never appears (also after the first was completed or dead-lettered, inside one batch, against a scheduled message). Window at most 5 minutes | Re-send never trusts a send on such an entity: the [message ID rule](resend.md#message-id-rule) |
| With duplicate detection off, the reported window is 00:10:00 whatever the file says | The properties section says it shows what the emulator reports |
| Abandons in the dead-letter sub-queue do not raise the delivery count (Azure's do) | The re-send confirmation says both |
| Lags after heavy work: a receive can come back empty while messages are there | Purge, re-send and dead-letter retry an empty receive up to a stall limit |
| Accepts an Abandon after the lock ran out; reports a lost lock for Complete and Dead-letter | Receive mode reports such an abandon as abandoned |
| Intended for sequential testing; no SLA | Integration tests share one emulator and one client per assembly |
| No UI, no metrics; not compatible with the community Service Bus Explorer | Why the project exists; charts stay out of scope |
