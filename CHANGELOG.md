# Changelog

## [2.1.0](https://github.com/wondertalik/servicebus-emulator-explorer/compare/v2.0.0...v2.1.0) (2026-12-24)


### Features

* message panel under the list, with row click, select all and copy of the properties ([#38](https://github.com/wondertalik/servicebus-emulator-explorer/issues/38)) ([c46ba29](https://github.com/wondertalik/servicebus-emulator-explorer/commit/c46ba29b9c9fd7e2af452c7e92da930aeb9d8492))


### Dependencies

* bump ModelContextProtocol.AspNetCore from 2.4.1 to 2.5.0 ([#43](https://github.com/wondertalik/servicebus-emulator-explorer/issues/43)) ([92515ea](https://github.com/wondertalik/servicebus-emulator-explorer/commit/92515ea10d1e5a02b07cf1f16b3c529000dd0a67))


### Continuous Integration

* bump the actions-minor-and-patch group with 3 updates ([#42](https://github.com/wondertalik/servicebus-emulator-explorer/issues/42)) ([9b4e5aa](https://github.com/wondertalik/servicebus-emulator-explorer/commit/9b4e5aa5b33ec9065561ca05c68044e5358453d2))
* preview image for every code change on main ([#40](https://github.com/wondertalik/servicebus-emulator-explorer/issues/40)) ([47c8ad8](https://github.com/wondertalik/servicebus-emulator-explorer/commit/47c8ad80fd479fabd219e4e63e745278187c38e2))
* regenerate the lock files on Dependabot pull requests ([#45](https://github.com/wondertalik/servicebus-emulator-explorer/issues/45)) ([82672bb](https://github.com/wondertalik/servicebus-emulator-explorer/commit/82672bb970cd76f1bc3248872aca22461e54f0e3))


### Tests

* two integration tests no longer depend on the emulator's timing ([#41](https://github.com/wondertalik/servicebus-emulator-explorer/issues/41)) ([f3dcbb1](https://github.com/wondertalik/servicebus-emulator-explorer/commit/f3dcbb1783e49aa8ddfe44c01eda3dd7b68148d1))

## [2.0.0](https://github.com/wondertalik/servicebus-emulator-explorer/compare/v1.2.1...v2.0.0) (2026-12-13)


### ⚠ BREAKING CHANGES

* send panel with file load, portal properties, typed custom properties and repeat send ([#37](https://github.com/wondertalik/servicebus-emulator-explorer/issues/37))

### Features

* send panel with file load, portal properties, typed custom properties and repeat send ([#37](https://github.com/wondertalik/servicebus-emulator-explorer/issues/37)) ([9b8d8d8](https://github.com/wondertalik/servicebus-emulator-explorer/commit/9b8d8d87838d8f088b446326278c81882dcea948))


### Documentation

* archive the task boards and describe features in docs/features ([#35](https://github.com/wondertalik/servicebus-emulator-explorer/issues/35)) ([fe5a56e](https://github.com/wondertalik/servicebus-emulator-explorer/commit/fe5a56e4a86ab59f1807397af86f18e48e34e722))

## [1.2.1](https://github.com/wondertalik/servicebus-emulator-explorer/compare/v1.2.0...v1.2.1) (2026-12-13)


### Continuous Integration

* bump googleapis/release-please-action ([#34](https://github.com/wondertalik/servicebus-emulator-explorer/issues/34)) ([116fa93](https://github.com/wondertalik/servicebus-emulator-explorer/commit/116fa93db559bd4163a4fa01be0e0442390ecb8d))


### Documentation

* run the explorer with Aspire ([#32](https://github.com/wondertalik/servicebus-emulator-explorer/issues/32)) ([40a3a13](https://github.com/wondertalik/servicebus-emulator-explorer/commit/40a3a133febc650210f6694de64fb56e9efc8f3c))

## [1.2.0](https://github.com/wondertalik/servicebus-emulator-explorer/compare/v1.1.0...v1.2.0) (2026-12-12)


### Features

* add receive mode ([#27](https://github.com/wondertalik/servicebus-emulator-explorer/issues/27)) ([d784559](https://github.com/wondertalik/servicebus-emulator-explorer/commit/d78455998bcf93a362b2d1ce71b416a4d6ca6a17))
* is-21 move selected messages to dead letter ([#24](https://github.com/wondertalik/servicebus-emulator-explorer/issues/24)) ([ac5c410](https://github.com/wondertalik/servicebus-emulator-explorer/commit/ac5c4101be52a3d943cf64860faf63d41917ce68))
* project page on GitHub Pages ([#18](https://github.com/wondertalik/servicebus-emulator-explorer/issues/18)) ([0655671](https://github.com/wondertalik/servicebus-emulator-explorer/commit/0655671bcc274fb57f315b10f2796a9117090ad6))


### Code Refactoring

* one explorer port, 8390 everywhere ([#15](https://github.com/wondertalik/servicebus-emulator-explorer/issues/15)) ([be70959](https://github.com/wondertalik/servicebus-emulator-explorer/commit/be70959af37df3268890a6f1eb83379059639bc6))


### Dependencies

* Bump the nuget-minor-and-patch group with 3 updates ([#20](https://github.com/wondertalik/servicebus-emulator-explorer/issues/20)) ([a0961f2](https://github.com/wondertalik/servicebus-emulator-explorer/commit/a0961f2b8a14923630f9ff5c5c7088122452ec55))


### Continuous Integration

* add code coverage with codecov ([#28](https://github.com/wondertalik/servicebus-emulator-explorer/issues/28)) ([1f847ff](https://github.com/wondertalik/servicebus-emulator-explorer/commit/1f847ffca2cba99ce67e6051be49a63a3fd06137))
* bump googleapis/release-please-action from 5.0.0 to 5.0.1 ([#26](https://github.com/wondertalik/servicebus-emulator-explorer/issues/26)) ([01136d6](https://github.com/wondertalik/servicebus-emulator-explorer/commit/01136d61473fb4cfd73e7cbda2a4ce340cc5e523))
* close the code coverage board and turn off the codecov cli plugins ([#31](https://github.com/wondertalik/servicebus-emulator-explorer/issues/31)) ([47fd517](https://github.com/wondertalik/servicebus-emulator-explorer/commit/47fd517fc3e45ed00a258e970c3710ad73b78426))
* dependabot watches the .net sdk in global.json ([#25](https://github.com/wondertalik/servicebus-emulator-explorer/issues/25)) ([5c3050a](https://github.com/wondertalik/servicebus-emulator-explorer/commit/5c3050a57f6cba30f9a6aaf9230e001d54395eaa))
* playground workflow for trying out Actions steps without merging ([#17](https://github.com/wondertalik/servicebus-emulator-explorer/issues/17)) ([938a9be](https://github.com/wondertalik/servicebus-emulator-explorer/commit/938a9beffb21935bb14e76601f34790b148eca47))


### Documentation

* MCP guide covers .mcp.json by hand and keeping the token in the shell ([#19](https://github.com/wondertalik/servicebus-emulator-explorer/issues/19)) ([f6ca4db](https://github.com/wondertalik/servicebus-emulator-explorer/commit/f6ca4db3508bf486aaeec83291a55dd59c884768))

## [1.1.0](https://github.com/wondertalik/servicebus-emulator-explorer/compare/v1.0.0...v1.1.0) (2026-12-03)


### Features

* add MCP server for AI coding agents ([#8](https://github.com/wondertalik/servicebus-emulator-explorer/issues/8)) ([94b18c0](https://github.com/wondertalik/servicebus-emulator-explorer/commit/94b18c026ac3ee6a314e9940ad656decc1131133))
* navigation bar, links and settings ([#11](https://github.com/wondertalik/servicebus-emulator-explorer/issues/11)) ([8e92cc9](https://github.com/wondertalik/servicebus-emulator-explorer/commit/8e92cc9348675968eb9b0c22b709da3888c7cdd9))


### Bug Fixes

* no navigation while an explorer page is rendered on the server or torn down ([#14](https://github.com/wondertalik/servicebus-emulator-explorer/issues/14)) ([31a83cd](https://github.com/wondertalik/servicebus-emulator-explorer/commit/31a83cd459772c51bdad895236b9aec237d65e80))
* re-send loses the message on entities with duplicate detection ([#6](https://github.com/wondertalik/servicebus-emulator-explorer/issues/6)) ([30d6fc3](https://github.com/wondertalik/servicebus-emulator-explorer/commit/30d6fc354fdb25bfa6558d216a773db796dd28ef))


### Continuous Integration

* open release PRs through a GitHub App so their checks run ([#10](https://github.com/wondertalik/servicebus-emulator-explorer/issues/10)) ([7533bb3](https://github.com/wondertalik/servicebus-emulator-explorer/commit/7533bb3701c45285af71dac064ecfd5c8ac7e2ae))
* skip build-test and container when only docs change ([#13](https://github.com/wondertalik/servicebus-emulator-explorer/issues/13)) ([f1fea22](https://github.com/wondertalik/servicebus-emulator-explorer/commit/f1fea221c438ff41f08d394699131722c33ba280))


### Documentation

* describe the current state only; phase 9 ships in 1.1.0 ([#12](https://github.com/wondertalik/servicebus-emulator-explorer/issues/12)) ([ed61c4d](https://github.com/wondertalik/servicebus-emulator-explorer/commit/ed61c4d4184df09013390a85d11e13398584fa84))

## 1.0.0 (2026-12-02)


### Features

* configuration from appsettings, user-secrets and environment ([bfb2487](https://github.com/wondertalik/servicebus-emulator-explorer/commit/bfb248706120621becf7af3f459e0a65048e4ef9))
* connection badge and auto-refresh ([3137a9d](https://github.com/wondertalik/servicebus-emulator-explorer/commit/3137a9dd7eb1b9ae38628d46e6ee87ce4a84b9a0))
* dead-letter tab and subscription explorer ([ccd7677](https://github.com/wondertalik/servicebus-emulator-explorer/commit/ccd76773aa6b0ed2ab50998f3adeda012bce65c3))
* entity properties section ([b452810](https://github.com/wondertalik/servicebus-emulator-explorer/commit/b45281035c4cb9901bd300a5997ad5f61efa2665))
* fluent ui layout shell ([020ac2b](https://github.com/wondertalik/servicebus-emulator-explorer/commit/020ac2b0f2ada0eec7912df6da87c14726bb49e3))
* liveness endpoint and healthcheck self-probe ([163810a](https://github.com/wondertalik/servicebus-emulator-explorer/commit/163810ac9d6ebb5f9e4310c5ff20dcd908b41c2d))
* message detail panel ([701e84b](https://github.com/wondertalik/servicebus-emulator-explorer/commit/701e84bff80d3b1bbb466d185df0d3ab1bf8c922))
* peek messages on a queue ([824b950](https://github.com/wondertalik/servicebus-emulator-explorer/commit/824b950eaa1457f33dd5faf8f31ddcafa54eac31))
* purge queue and dead-letter queue ([f9501be](https://github.com/wondertalik/servicebus-emulator-explorer/commit/f9501be1bc12257eeb6c1db33a5d254d663a4714))
* queue list with message counts ([640823e](https://github.com/wondertalik/servicebus-emulator-explorer/commit/640823e2639088ebb5770c7210335b84bf0c8abf))
* re-send dead-lettered messages ([787488d](https://github.com/wondertalik/servicebus-emulator-explorer/commit/787488d525f72d59d11f3819059608a2da59fc0d))
* readiness check against the emulator ([216b436](https://github.com/wondertalik/servicebus-emulator-explorer/commit/216b436ee9eaa763978d4ace6d5911591d81d1e7))
* send messages and read-only mode ([3989e20](https://github.com/wondertalik/servicebus-emulator-explorer/commit/3989e200896f508f3fec406abc95656bba1b57a0))
* service bus emulator explorer base version ([5c1e597](https://github.com/wondertalik/servicebus-emulator-explorer/commit/5c1e59775c37f33d5a1c9bca4a3227b7ad8c5b27))
* topic list with computed subscription count ([abdd27a](https://github.com/wondertalik/servicebus-emulator-explorer/commit/abdd27a7e0d4748330a831eb9dd9c326c57b81fa))
* topic page with subscriptions and rules ([2f67938](https://github.com/wondertalik/servicebus-emulator-explorer/commit/2f6793878db00e862962c264cd74b4cefcaab9d8))


### Bug Fixes

* drop the sidebar and show full entity names ([ba78800](https://github.com/wondertalik/servicebus-emulator-explorer/commit/ba78800b31cdfa75045cb52f2b3728d828cc47dc))
* keep the select column first on the dead-letter tab ([f880a5c](https://github.com/wondertalik/servicebus-emulator-explorer/commit/f880a5c9a9008af2d8d024cc8ca537113c8eede9))
* listen on localhost only outside a container ([991d087](https://github.com/wondertalik/servicebus-emulator-explorer/commit/991d087a5d77bc6545b9cbfd238720e85e917bf2))
* razor markup and usings flagged by code inspection ([1d79008](https://github.com/wondertalik/servicebus-emulator-explorer/commit/1d79008daf05cf18b852a9ee41d4465ff68d1383))
* remove unused usings left by the properties change ([e1843c7](https://github.com/wondertalik/servicebus-emulator-explorer/commit/e1843c78f814f08fccc47048a561c5b18a9436f3))


### Continuous Integration

* build, test and container health ([44930f4](https://github.com/wondertalik/servicebus-emulator-explorer/commit/44930f49423b5e0f8281acaa1d101b7cf2d9772c))
* code inspection for razor and c# ([86c42e4](https://github.com/wondertalik/servicebus-emulator-explorer/commit/86c42e4c6ecc5704060f2e1a98aa78bc0a32c2cd))
* guard checks and dependabot ([958f658](https://github.com/wondertalik/servicebus-emulator-explorer/commit/958f6580d5a6c07cd85d079bfd87878896af1576))
* publish image to ghcr on release ([58f3db5](https://github.com/wondertalik/servicebus-emulator-explorer/commit/58f3db56f8b25bdfc75db85448d0a5e39900756e))
* release-please configuration ([29dab1c](https://github.com/wondertalik/servicebus-emulator-explorer/commit/29dab1c97242b88cc3fdd2570060890b6a2862b8))


### Documentation

* compute message counts by peeking ([6db0079](https://github.com/wondertalik/servicebus-emulator-explorer/commit/6db0079f21c19079f55b89d6fd927f08e8e2faaf))
* plan an MCP server for 0.2.0 ([fc2a6d2](https://github.com/wondertalik/servicebus-emulator-explorer/commit/fc2a6d2258ef90369418c8b799a9da71611d80f8))
* readme, screenshots and guides ([4b376ce](https://github.com/wondertalik/servicebus-emulator-explorer/commit/4b376ce41bfdb1e4a915114e7ca4f6464184ce7a))
* specification, plan and task list ([811c36b](https://github.com/wondertalik/servicebus-emulator-explorer/commit/811c36b87ef17189645da9b60beac0f8c4f539b3))


### Tests

* unit and integration test projects ([2a1a924](https://github.com/wondertalik/servicebus-emulator-explorer/commit/2a1a9244174ed8e5de7af337f49c332713ae4190))


### Build System

* config secret guard and pre-commit hook ([747a184](https://github.com/wondertalik/servicebus-emulator-explorer/commit/747a184d27dc5d240c9fe1c6d351172b9b3d4d93))
* docker image with healthcheck and compose overlay ([6d93c8a](https://github.com/wondertalik/servicebus-emulator-explorer/commit/6d93c8a8dd3563db674e08a5346d0f8423ebd549))
* local emulator stack ([25ca04e](https://github.com/wondertalik/servicebus-emulator-explorer/commit/25ca04e1926a853f5f4d426365aadf3b351c9f41))
* resharper formatter and editorconfig ([20c7f4b](https://github.com/wondertalik/servicebus-emulator-explorer/commit/20c7f4b7aa9c2d4cd86bd0c992a746dff2a4db54))
* solution skeleton on .NET 11 ([81ddc29](https://github.com/wondertalik/servicebus-emulator-explorer/commit/81ddc293b65206572ccbc1f80932d9b4fc71084d))


### Agents

* project instructions ([89ff77b](https://github.com/wondertalik/servicebus-emulator-explorer/commit/89ff77bf76d9e0965ada33ceda5d04a937a7c5c1))
* secret read guards for coding agents ([7c7120c](https://github.com/wondertalik/servicebus-emulator-explorer/commit/7c7120cec26f67831971859b29f00b3f5d2e0683))
* trim derivable lines from project instructions ([da50851](https://github.com/wondertalik/servicebus-emulator-explorer/commit/da508511473eefbe1db2f96769dd67b4c020eeb1))
