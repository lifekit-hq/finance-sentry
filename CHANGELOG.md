# Changelog

All notable changes to Finance Sentry are documented here. The format follows
[Conventional Commits](https://www.conventionalcommits.org/) and versions follow
[Semantic Versioning](https://semver.org/). Entries from v0.12.0 onward are
generated automatically by [release-please](https://github.com/googleapis/release-please).

## [1.27.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.26.0...v1.27.0) (2027-01-02)


### Features

* **alerts:** report failing syncs and data sources to the shared error tracker ([d8baf31](https://github.com/lifekit-hq/finance-sentry/commit/d8baf316e7bc165868205c7d70c46cb076ce7e7b))
* **observability:** report api, MCP, gateway and browser errors to the shared tracker ([ed4cb10](https://github.com/lifekit-hq/finance-sentry/commit/ed4cb10fd6f07fd2c6d0442c22623f134c434bbe))
* **ui:** add Change category to the Transactions detail and name money in ([fa27aba](https://github.com/lifekit-hq/finance-sentry/commit/fa27aba54a54493b9f0cab82a6a6282b39a8369c))
* **ui:** give the remaining screens the concept's rows, sheets and panes ([f1deecf](https://github.com/lifekit-hq/finance-sentry/commit/f1deecff8d94aec932d10e9abce850d94c9f63a4))
* **ui:** let phone list pages scroll as one and open Transactions on This month ([11f09af](https://github.com/lifekit-hq/finance-sentry/commit/11f09af5edcc1afb1a4050e79e804307971b0a6e))
* **ui:** move the alerts screen to the agreed concept ([722fe5f](https://github.com/lifekit-hq/finance-sentry/commit/722fe5f3dbebaa4a6d43f321fa7387cb6e908639))
* **ui:** move the main screens to the agreed concept ([fbf7e1f](https://github.com/lifekit-hq/finance-sentry/commit/fbf7e1fea2063ae4539af4220d82431d5980b8d3))
* **ui:** say one fact under each More page entry ([7585be1](https://github.com/lifekit-hq/finance-sentry/commit/7585be197cc26f264e9d608823b2349f10ca8617))


### Bug Fixes

* **alerts:** stop logging a duplicate sync-day insert at Error when two accounts sync together ([9c5388c](https://github.com/lifekit-hq/finance-sentry/commit/9c5388c73da736ca502e0fd229cab2608b12d88f))
* **api:** answer 503 when a provider cannot be reached, and say so on the connect screen ([f5399bc](https://github.com/lifekit-hq/finance-sentry/commit/f5399bc56054dca540d696ddea2c7385c12ef62c))
* **deploy:** declare the error tracker label on each service ([5f909b5](https://github.com/lifekit-hq/finance-sentry/commit/5f909b5dce1231c98a7da814230576d950e69af4))
* **frontend:** drop the black-translucent iOS status bar meta ([88c04ef](https://github.com/lifekit-hq/finance-sentry/commit/88c04efbb9ac88b16eb8052d8c2061f5212008f5))
* **gateway:** stop forwarding cookies to the static frontend ([9c2ad02](https://github.com/lifekit-hq/finance-sentry/commit/9c2ad0269748dad9cdc28d6710bf1d9b69a3177a))
* **http:** leave a provider failure's error level to its caller ([3ab7f7b](https://github.com/lifekit-hq/finance-sentry/commit/3ab7f7b9ea0400ed6e9e2d9cdb853f21bb708752))
* **http:** stop retrying a provider's 501, a permanent answer ([a3e2201](https://github.com/lifekit-hq/finance-sentry/commit/a3e2201be1697770eecc4d8f1e11c581b5533c4e))
* **mcp:** log a caller's hang-up as a 499 at Information, not an error ([24d7f9f](https://github.com/lifekit-hq/finance-sentry/commit/24d7f9f11182dfaeada7509f733ef54715567d6e))
* **observability:** log expected startup failures below Error ([db7c61a](https://github.com/lifekit-hq/finance-sentry/commit/db7c61aa2de0018e06d2e8af1fe209f709531816))
* **observability:** remove provider bodies inside quoted log values before the tracker ([75819f9](https://github.com/lifekit-hq/finance-sentry/commit/75819f97cbc699e21cf410e5b4a925d9e0cc6c3d))
* **observability:** report only 5xx api exceptions to the error tracker ([0abc2fb](https://github.com/lifekit-hq/finance-sentry/commit/0abc2fbd4344df5496abc1316ac8bc24dcd82b23))
* **radar:** read the portfolio scan's book and drift one after another ([194d0e0](https://github.com/lifekit-hq/finance-sentry/commit/194d0e0318d43a52995c77b047005f7118a7f5cf))
* **research:** keep analyst source failure streaks across restarts ([8e82022](https://github.com/lifekit-hq/finance-sentry/commit/8e820221f1074f3fda98f527de26cbaadd404838))
* **research:** label fund rule conditions by their share and read symbol-less cash as cash ([187c722](https://github.com/lifekit-hq/finance-sentry/commit/187c72270c53a28f60147c4907e4083af40f6aec))
* **research:** log a GDELT phrase it would not answer below Error ([4bbd5e0](https://github.com/lifekit-hq/finance-sentry/commit/4bbd5e0243c1d7349411a9af69bf4214f9c1df61))
* **research:** read the verdict chips' scorecards side by side ([6a962f8](https://github.com/lifekit-hq/finance-sentry/commit/6a962f81808b8d78d192df7d6c5abdb04abcde62))
* **research:** score fund holdings under their equity listing and keep cash out of the share ([17e367a](https://github.com/lifekit-hq/finance-sentry/commit/17e367ab13ce3c453a564defc609465f1819fbc7))
* **sync:** keep Binance's error text out of exception messages ([c3e30c5](https://github.com/lifekit-hq/finance-sentry/commit/c3e30c5e22eef232780c92d294255a0263c84d85))
* **sync:** keep provider error bodies out of exception messages ([1e804b5](https://github.com/lifekit-hq/finance-sentry/commit/1e804b5f9aaa014a431e8d8c056fe5c357baa415))
* **sync:** keep Revolut X's error text out of exception messages ([01a73f2](https://github.com/lifekit-hq/finance-sentry/commit/01a73f29bcf1b657433acd80a791678cb6bee282))
* **sync:** log a provider outage in a scheduled sync as a warning, not an error ([ae0299a](https://github.com/lifekit-hq/finance-sentry/commit/ae0299aa642265982cd78eb02359c1d170cd2b40))
* **sync:** remove a bank link in one delete instead of loading its history ([91de17b](https://github.com/lifekit-hq/finance-sentry/commit/91de17bda627518d8463104029f571186bcf96fd))
* **ui:** give loading skeleton rows the gaps of the loaded rows ([0026850](https://github.com/lifekit-hq/finance-sentry/commit/002685052e6aa06b237227d90501a2568bf0378b))
* **ui:** reload the unattended days with the accounts on pull to refresh ([a7f8838](https://github.com/lifekit-hq/finance-sentry/commit/a7f8838a919dd613d9b72926d21666d06d2681cc))
* **ui:** show the alerts page as a plain list while it has no alerts ([0ff2095](https://github.com/lifekit-hq/finance-sentry/commit/0ff2095633d78743d785d64b7576900d1f4d49d9))
* **ui:** write the order heading in sentence case and keep facts apart by gaps ([1aa9b7e](https://github.com/lifekit-hq/finance-sentry/commit/1aa9b7e3091337a508a74f9c6abb8815bccc2b64))
* **wealth:** keep IBKR synced when only its Flex feed needs a token ([eacd1ce](https://github.com/lifekit-hq/finance-sentry/commit/eacd1ceea59b22b8820fe41590274a51590e3b7d))


### Refactoring

* **ui:** remove the ledger's unused top category and a stale lint exemption ([6a6a59b](https://github.com/lifekit-hq/finance-sentry/commit/6a6a59bfbf2dc5f8a5956988008741d3b25c4486))


### Documentation

* **design:** record Home's 320px PC rail as the agreed width ([78f52d8](https://github.com/lifekit-hq/finance-sentry/commit/78f52d8862ac7ce2ea833154da754f78baf97206))
* **money:** name the screens that show a category breakdown in section 6 ([9a34232](https://github.com/lifekit-hq/finance-sentry/commit/9a3423272918592fecee4161c308d6ecd9953f9e))

## [1.26.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.25.0...v1.26.0) (2026-12-28)


### Features

* **alerts:** open a deduplicated issue when a data source goes stale ([8249dc2](https://github.com/lifekit-hq/finance-sentry/commit/8249dc2f79d0a6d65d3e9ce8258420661015ed96))
* **banksync:** read the Revolut credit card through Enable Banking ([15bf5d1](https://github.com/lifekit-hq/finance-sentry/commit/15bf5d179ddde1cd119a0f6326e1764109825165))
* **harness:** weekly outcome metrics in one data file ([9666499](https://github.com/lifekit-hq/finance-sentry/commit/96664993ea0b0766dd7e5ef457a20ed23f547f98)), refs [#1624](https://github.com/lifekit-hq/finance-sentry/issues/1624)
* **ledger:** judge each call by the business and price tag ([5a6bd4c](https://github.com/lifekit-hq/finance-sentry/commit/5a6bd4c8795e09f056cd9c99bc291b27fb0d22ed))
* **mcp:** report essential and other outflow and account type ([97bffd6](https://github.com/lifekit-hq/finance-sentry/commit/97bffd6c4bf91b56fc1b69efe79e3e5088fd6be9))
* **radar:** add the since-inception book return vs SPY ([5e8b90c](https://github.com/lifekit-hq/finance-sentry/commit/5e8b90c25098299ac327c451943959541401eec3)), refs [#1575](https://github.com/lifekit-hq/finance-sentry/issues/1575)
* **research:** fill missing DCF inputs from SEC, SPY returns and an earlier capex year ([20805f0](https://github.com/lifekit-hq/finance-sentry/commit/20805f058c744d441a64e0d088898dfa9119055b))
* **research:** judge a share by its business and its price tag, not by the price trend ([89344ac](https://github.com/lifekit-hq/finance-sentry/commit/89344ac9f7834c6f2172918eb16044d2fe498b97))
* **secrets:** deploy with its own key file and publish docker/.env.sops through the stack's script ([548bff3](https://github.com/lifekit-hq/finance-sentry/commit/548bff3abc159cf4aa03dee2580d253cae73704d))
* **sync:** count unattended sync days per account ([1df9aaf](https://github.com/lifekit-hq/finance-sentry/commit/1df9aaf7e0500a3c3cf4171fe169ab04a17490de))
* **sync:** end the sync streak on a manual data fix and carry it in the weekly metrics ([f1f8695](https://github.com/lifekit-hq/finance-sentry/commit/f1f8695cc4ea090fab4f2edbe6c26700191626fb))
* **sync:** open a deduplicated issue when a sync keeps failing ([ed74db4](https://github.com/lifekit-hq/finance-sentry/commit/ed74db49f4940c827b487de64a6d6f9b73133a0c))
* **ui:** move @lifekit-hq/* from 5.8 to 7.1 (Warm base) ([53dff17](https://github.com/lifekit-hq/finance-sentry/commit/53dff178d6b20ba75bb19be06bf7ce89b0707fcb))


### Bug Fixes

* **agent:** cut Ledger's OpenClaw rulebook to rules only, under 8 KB ([#1610](https://github.com/lifekit-hq/finance-sentry/issues/1610)) ([13ccaae](https://github.com/lifekit-hq/finance-sentry/commit/13ccaae041d04bdb7eae93dac6e8c90bb47a4adc))
* **alerts:** file the MCP host's own SEC ticker map failures as issues ([ea422b6](https://github.com/lifekit-hq/finance-sentry/commit/ea422b6e2ebf3dcdb0e81a23efefb3c129266787)), refs [#1630](https://github.com/lifekit-hq/finance-sentry/issues/1630)
* **bank-sync,assets:** land deep links on their target when the page loads slowly ([5c75fad](https://github.com/lifekit-hq/finance-sentry/commit/5c75fad1828414ce0570f5248d9689611eba8f63))
* **bank-sync:** one path and one definition per Home figure ([a70e552](https://github.com/lifekit-hq/finance-sentry/commit/a70e55236c4c14e8f5f3df9cd4e7e3830516cb61)), refs [#1577](https://github.com/lifekit-hq/finance-sentry/issues/1577)
* **banksync:** finish bank links in whichever signed-in browser the bank returns to ([29e5184](https://github.com/lifekit-hq/finance-sentry/commit/29e5184261c6b274d049f083406755ffb390bffa))
* **banksync:** store Enable Banking accounts under a fixed-length id ([ecc36cc](https://github.com/lifekit-hq/finance-sentry/commit/ecc36cc976e4ff9ed080c6a6ab52cf4e4ea503a5))
* **budgets:** count a month as a coverage gap only past a week of hole days ([a2ee917](https://github.com/lifekit-hq/finance-sentry/commit/a2ee9172480cb8de6d10939cdc467a0214e1d76e))
* **ci:** block image scans only on fixes built for the image's architecture ([854dd78](https://github.com/lifekit-hq/finance-sentry/commit/854dd786968bc882e70917861e77fb33a5a0d559))
* **ci:** move Weekly Release to the shared workflow v9.6.1 ([0ee9386](https://github.com/lifekit-hq/finance-sentry/commit/0ee9386167b7922ed759e7040358280720b64f51))
* **ci:** publish Docker Build images when dispatched on main ([b4634ea](https://github.com/lifekit-hq/finance-sentry/commit/b4634ea7335576757171989885c0a445606141dd))
* **ci:** retry an image push that ghcr.io answers with unknown blob ([e9888dd](https://github.com/lifekit-hq/finance-sentry/commit/e9888dd873a237f266baf363369d4e2116d8f955))
* **ci:** run Frontend CI when a file its checks read changes ([62f731c](https://github.com/lifekit-hq/finance-sentry/commit/62f731ce60c0b416d69b627536dbc279a918e025))
* **ci:** run the backend tests when a doc they read changes ([69b682e](https://github.com/lifekit-hq/finance-sentry/commit/69b682ebd06582caca63793d26db8ac3c150197f))
* **ci:** run the post-deploy smoke at smoke.yml v3 ([d0fa7ca](https://github.com/lifekit-hq/finance-sentry/commit/d0fa7ca6bf4fdec15a2b4aa3e00a9163a41a8919))
* **decisions:** read a coin proposal's size in coin units, not shares ([c55d52e](https://github.com/lifekit-hq/finance-sentry/commit/c55d52ef86f90dea30b4cf0acca573ee75c39f9d))
* **decisions:** stop the Decisions page intro from naming IBKR for every order ([27199d3](https://github.com/lifekit-hq/finance-sentry/commit/27199d380c0b2746e93f3b7b487ac76784e87dbb))
* **deploy:** decrypt with the deploy key alone through sops-one-key ([3e661d1](https://github.com/lifekit-hq/finance-sentry/commit/3e661d1f2873d92dae50fd0a15667cea1ac83b05))
* **deps:** clear known-vulnerable dependencies for the Scorecard check ([0856f14](https://github.com/lifekit-hq/finance-sentry/commit/0856f1488f6a40da5149ab3ee9348df00715e7d3))
* drop the tables the removed pieces left behind ([058ab35](https://github.com/lifekit-hq/finance-sentry/commit/058ab3511e85d790532455439e1575406b8a8e23))
* **gateway:** log traced requests and drop successful health probe lines ([fee37eb](https://github.com/lifekit-hq/finance-sentry/commit/fee37ebe53cf047ecf74db57d6f3a8e9dbe7e15c))
* keep the values a risk-rule or policy statement save does not name ([5a84bb3](https://github.com/lifekit-hq/finance-sentry/commit/5a84bb377b42176ddbf373bb95780c65ff066843))
* make dispatch, decide and ack writes conditional or transactional ([b46e231](https://github.com/lifekit-hq/finance-sentry/commit/b46e2313f5426119dcfc750dcf2910d87c141770))
* **mcp:** load live exchange rates in the MCP host ([8ca4c20](https://github.com/lifekit-hq/finance-sentry/commit/8ca4c2036d43541d7a0f42973decc1b64ec01345))
* **mcp:** surface source failures instead of returning empty results ([a35ea54](https://github.com/lifekit-hq/finance-sentry/commit/a35ea54bfb48d311ae2be096257c61d325834376))
* name a sold coin's crypto venue in its buy-back order ([91feb4a](https://github.com/lifekit-hq/finance-sentry/commit/91feb4ab2d5bd5495367e1a338d5d31ebffe3f96))
* point five design-time factories at the app's migrations history table ([77fdd2c](https://github.com/lifekit-hq/finance-sentry/commit/77fdd2c04ef7ced63f6209d0d62ed394f9024f19))
* remove the unused pieces ticked on the clean-up plan ([8545bfb](https://github.com/lifekit-hq/finance-sentry/commit/8545bfbf29e24639b51746fec4ff4ff2d6647a0c))
* **research:** build every enterprise value from market cap, debt and cash in the reporting currency ([082b473](https://github.com/lifekit-hq/finance-sentry/commit/082b4734da8cb2bee1fd970d010d0b42b133aea2))
* **research:** cap high DCF tax rates at 40% and flag a far-off base year ([2c2f212](https://github.com/lifekit-hq/finance-sentry/commit/2c2f212a3841c3514052e3e8a1cae0e4569946db))
* **research:** count depletion in the DCF's depreciation add-back ([6fcc1d6](https://github.com/lifekit-hq/finance-sentry/commit/6fcc1d6f128f0fafa038c2f49eec7cc0fa07cae6))
* **research:** cut a DCF interest rate over the ceiling to it when the filer paid most of it in cash ([36f1169](https://github.com/lifekit-hq/finance-sentry/commit/36f1169051051643c567d624935e962a34b4c82c))
* **research:** default an implausible DCF cost of debt and flag omitted equity investments ([f694e8e](https://github.com/lifekit-hq/finance-sentry/commit/f694e8e2d01edd44264953c2983d7e5befec93db))
* **research:** expire a thesis revision only while it is still pending ([174d257](https://github.com/lifekit-hq/finance-sentry/commit/174d257d25bb7e3ca6e4f2a526342ba9b40486ea))
* **research:** flag a DCF revenue CAGR that spans an acquisition ([12abfdb](https://github.com/lifekit-hq/finance-sentry/commit/12abfdbd7fc194865259362952d06fd5c0c14d17))
* **research:** flag a valuation conversion on the fallback rate as FX_SEED_RATE ([c0e6339](https://github.com/lifekit-hq/finance-sentry/commit/c0e63399a425aa66f3d0182eb812844de20cbb00))
* **research:** floor the DCF cost of equity at the default cost of debt ([17621bb](https://github.com/lifekit-hq/finance-sentry/commit/17621bb1d3d10fbd84b0956030274b827bfe1abe))
* **research:** keep an owner-dismissed thesis break closed until its evidence changes ([01f4b70](https://github.com/lifekit-hq/finance-sentry/commit/01f4b704834edf71b9155b1b5adf66a83132d215))
* **research:** keep each fundamentals period Yahoo serves so short series fill ([1870b6a](https://github.com/lifekit-hq/finance-sentry/commit/1870b6a150fceada7d1e3ed76064fb1d704d9319))
* **research:** let the thesis monitor read the triggers it reported as having no data ([acbfd98](https://github.com/lifekit-hq/finance-sentry/commit/acbfd98c2359f087d1b79fd0d398ae2ab11a1040))
* **research:** measure a high DCF tax rate before unusual items ([5515026](https://github.com/lifekit-hq/finance-sentry/commit/5515026d6c946784fc780db2213fb7b8bd8ac639))
* **research:** price a coin thesis no venue recorded under its dollar pair ([c767b63](https://github.com/lifekit-hq/finance-sentry/commit/c767b637315f39eec8f96221962feda5938deff5))
* **research:** price a thesis whose ticker names no instrument on its chosen stand-in ([572153b](https://github.com/lifekit-hq/finance-sentry/commit/572153b4ecacf71782eb711633425de4bd477559))
* **research:** quote a sold coin under its dollar pair in the dossier, charts and sizing ([cbb6bd5](https://github.com/lifekit-hq/finance-sentry/commit/cbb6bd57c3ff0028e692d4f8b3d378d94fc696de))
* **research:** read a coin's price under its dollar pair in every thesis price reader ([45b908c](https://github.com/lifekit-hq/finance-sentry/commit/45b908cdf402ebaf37b1cc788a7199394bdc62c2))
* **research:** read DCF revenue from OperatingRevenue when Yahoo serves no TotalRevenue ([1b64fd7](https://github.com/lifekit-hq/finance-sentry/commit/1b64fd71b88fa2c9e352668dc96c1e33e88b7919))
* **research:** read EDGAR revenue tagged including assessed tax ([15795b2](https://github.com/lifekit-hq/finance-sentry/commit/15795b2f4b1ac649303f9a7dd43c4710e40fca4d))
* **research:** read no growth off a zero or negative prior year in thesis triggers ([00afc87](https://github.com/lifekit-hq/finance-sentry/commit/00afc875d50263d09738b59540d8009d00be2c4c))
* **research:** report a trigger whose line its source does not serve as concept_not_reported ([7542ed5](https://github.com/lifekit-hq/finance-sentry/commit/7542ed53938416a1048a0ebee2ef43b77f53f3a7))
* **research:** score no quarterly growth off a zero or negative prior year ([23e806c](https://github.com/lifekit-hq/finance-sentry/commit/23e806c76574c81b0465367755e73bc1c3c9537a))
* **research:** shield DCF interest at no more than 40% and flag depreciation above capex ([121f4b9](https://github.com/lifekit-hq/finance-sentry/commit/121f4b9ca3f4cdc1ae4789161c6c9ae3f94cfef5))
* **research:** show why a price tag's DCF or peer comparison could not be read ([70d7a2b](https://github.com/lifekit-hq/finance-sentry/commit/70d7a2b14c455eeaafe32205440695712931f9fb))
* **research:** stop a write-off year's ROIC from reading zero NOPAT ([e2beec7](https://github.com/lifekit-hq/finance-sentry/commit/e2beec7a70b8f94df01ccdb1d95c36c5f0a83c73))
* **research:** value ADRs and dual-class names on the quoted listing's share basis ([3fa7a23](https://github.com/lifekit-hq/finance-sentry/commit/3fa7a23b694753753deb8e7cc1f66ecbbf7d5f18))
* **security:** escape line breaks in logged values through one shared rule ([ce7fe4b](https://github.com/lifekit-hq/finance-sentry/commit/ce7fe4b62e264f84b7c95146bdd2f29d801f4d4e))
* **security:** prompt for the Stitch API key in VS Code instead of committing it ([c240f83](https://github.com/lifekit-hq/finance-sentry/commit/c240f839718861c13e04ecf4096ce24a81052805))
* **sync,wealth:** make read-then-write sequences conditional or transactional ([9b69458](https://github.com/lifekit-hq/finance-sentry/commit/9b69458707049f5d6580123890c0feb15d8e6f7f)), refs [#1629](https://github.com/lifekit-hq/finance-sentry/issues/1629)
* **sync:** end the sync streak when the owner reconnects a working connection ([a1e0d18](https://github.com/lifekit-hq/finance-sentry/commit/a1e0d1822e299fa58415081435afb8b1d434a9a9)), refs [#1623](https://github.com/lifekit-hq/finance-sentry/issues/1623)
* **sync:** hold any other single failure on shadow-mode paths until a later attempt fails too ([192baea](https://github.com/lifekit-hq/finance-sentry/commit/192baea96469a921ee8df353e5576006b5044b53))
* **sync:** tell a refused credential only after a later attempt is refused too ([cd70fba](https://github.com/lifekit-hq/finance-sentry/commit/cd70fba5801db02dffdecb9e36718a31a95ca977))
* **sync:** wait for a confirmed refusal on shadow-mode sync paths too ([2f6eebb](https://github.com/lifekit-hq/finance-sentry/commit/2f6eebb184c5fa57a039b36953bb6052fecdac40))
* **tests:** run no Hangfire jobs in the Testing host ([59dc206](https://github.com/lifekit-hq/finance-sentry/commit/59dc2063d63c3ef50f77ff99fa880c6f20276d00))


### Performance

* **mcp:** answer the first MCP calls after a restart in about 1 s ([46d9c70](https://github.com/lifekit-hq/finance-sentry/commit/46d9c704b6543606aaf15e7277a6515bc54ed723))


### Refactoring

* **assets:** read the resolved theme from AppearanceService ([a64153d](https://github.com/lifekit-hq/finance-sentry/commit/a64153da800b29357d9e1fc8f50b827856be09a2))
* **auth:** drop the unused theme intensity and its column ([a9fd458](https://github.com/lifekit-hq/finance-sentry/commit/a9fd4585d768ad4dc0bd94e6aa520ae96e9a28dd))
* **bank-sync:** remove the unread category and balance queries ([d91206d](https://github.com/lifekit-hq/finance-sentry/commit/d91206de46fd1db31451d01a12e5421bc247e46b))
* remove the table-less Agent and Budgets contexts ([7f85a81](https://github.com/lifekit-hq/finance-sentry/commit/7f85a81b4d74aff898f076bc4dcf32288ddbbd27))
* **research:** escape every logged ticker and symbol at its call site ([86a6c4b](https://github.com/lifekit-hq/finance-sentry/commit/86a6c4b354cc7dfe151883e8b95f9c913d81bb31))


### Documentation

* add scope freeze, harness budget, proof and gate rules to AGENTS.md ([c4adecf](https://github.com/lifekit-hq/finance-sentry/commit/c4adecf5e8ea162de9f1db55106a3addb625bdb0))
* adopt repository gold standard v2 in finance-sentry ([9b349d8](https://github.com/lifekit-hq/finance-sentry/commit/9b349d80b6012833bed549d480af21a2a6146781))
* **agent:** add Ledger's calendar-write rule and correct its vault-write line ([c144585](https://github.com/lifekit-hq/finance-sentry/commit/c144585e4e23a8d46528d1d8a2e7e7b3bf01d76d))
* **audit:** record the saved drawdown tolerance and position flag ([9323ffe](https://github.com/lifekit-hq/finance-sentry/commit/9323ffedca39c2e4bd9c617ebb23ffba6071c660))
* drop the deleted STATUS.md from the vault memory line ([d6a72dc](https://github.com/lifekit-hq/finance-sentry/commit/d6a72dc6eae897f213ed44bb761e008a3b81324b))
* make VISION.md the acceptance policy with measurable Done ([d0dcdf1](https://github.com/lifekit-hq/finance-sentry/commit/d0dcdf14df8283031c63c0fa7bdd4e233f12dee0))
* **security:** record that a new CodeQL alert of medium severity holds the merge ([4893011](https://github.com/lifekit-hq/finance-sentry/commit/4893011361b58075d8b2257ed59662835f857a8c))
* **standard:** adopt gold standard v4 ([5322aff](https://github.com/lifekit-hq/finance-sentry/commit/5322aff14b3b39c16f5946d598e789e49031d319))
* truth pass on the constitution and agent docs ([415f2d3](https://github.com/lifekit-hq/finance-sentry/commit/415f2d3a387389e14eb227fa61e429f1b8b11cc1))

## [1.25.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.24.0...v1.25.0) (2026-12-10)


### Features

* **harness:** add retro packet and cycle-decision check for the outer loop ([#1592](https://github.com/lifekit-hq/finance-sentry/issues/1592)) ([f513a34](https://github.com/lifekit-hq/finance-sentry/commit/f513a34dde1a1c2dfee3642b03c22543568b0b50))


### Bug Fixes

* **deps:** pin Microsoft.Bcl.Cryptography 10.0.16 for GHSA-jhxf-6qff-p2jg ([#1603](https://github.com/lifekit-hq/finance-sentry/issues/1603)) ([68723ee](https://github.com/lifekit-hq/finance-sentry/commit/68723ee9a6a6995a2cb95e09c0b3e87d7319e538)), closes [#1602](https://github.com/lifekit-hq/finance-sentry/issues/1602)

## [1.24.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.23.0...v1.24.0) (2026-12-03)


### Features

* **harness:** add attribution script and scorecard cycle history for the outer loop ([#1570](https://github.com/lifekit-hq/finance-sentry/issues/1570)) ([89167e9](https://github.com/lifekit-hq/finance-sentry/commit/89167e9c25a34ff2680aa7e91661d90f77c48ced))


### Bug Fixes

* **dashboard:** one set of days per Home range, and a "normal" baseline from before the window ([#1580](https://github.com/lifekit-hq/finance-sentry/issues/1580)) ([8649a77](https://github.com/lifekit-hq/finance-sentry/commit/8649a77934089d157e9931b85bbdf9206ae7beb5))
* **docker:** run the api on workstation GC with a 50% heap hard limit to stop it pinning its 1 GiB cap ([#1566](https://github.com/lifekit-hq/finance-sentry/issues/1566)) ([c61ae1a](https://github.com/lifekit-hq/finance-sentry/commit/c61ae1a36abf10dc3a444f5d5045f9267d1d83a3))
* **holdings:** show Book vs S&P 500 over 1Y and since inception, 3M as context ([#1582](https://github.com/lifekit-hq/finance-sentry/issues/1582)) ([303bd63](https://github.com/lifekit-hq/finance-sentry/commit/303bd639fb9aab7d2f2603cb770102b98e2df1e1))
* **research:** fix thesis monitor derived Q4 revenue, price_drawdown periods, and breached-on-save triggers ([#1572](https://github.com/lifekit-hq/finance-sentry/issues/1572)) ([13be8b8](https://github.com/lifekit-hq/finance-sentry/commit/13be8b8d14200311afa21a30ccb20b1b51663f54))


### Documentation

* **audit:** trace every Home dashboard number to its formula, inputs and model statement ([#1579](https://github.com/lifekit-hq/finance-sentry/issues/1579)) ([c769969](https://github.com/lifekit-hq/finance-sentry/commit/c7699697d39e8d5803dc37e620c7d794cf644892))

## [1.23.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.22.0...v1.23.0) (2026-11-27)


### Features

* **holdings:** chart allocation drift and concentration over time in the risk picture ([#1543](https://github.com/lifekit-hq/finance-sentry/issues/1543)) ([0ad2414](https://github.com/lifekit-hq/finance-sentry/commit/0ad241434750f25897b01ed47e21d131373e1e70))
* **holdings:** show cost of investing in brokerage and crypto growth cards ([#1541](https://github.com/lifekit-hq/finance-sentry/issues/1541)) ([21152d6](https://github.com/lifekit-hq/finance-sentry/commit/21152d6fb9302571f35f591b591c9266104ee6f7))
* **holdings:** show income received at book level ([#1540](https://github.com/lifekit-hq/finance-sentry/issues/1540)) ([37df3b5](https://github.com/lifekit-hq/finance-sentry/commit/37df3b551fb054d5b8f7b10479b7a8b134032742))


### Bug Fixes

* **docker:** pin libxml2 to the CVE-2026-11979 fix and refresh apk layers daily in every image ([#1559](https://github.com/lifekit-hq/finance-sentry/issues/1559)) ([2cae51c](https://github.com/lifekit-hq/finance-sentry/commit/2cae51cde3f566e121c543e926081bc3fccb8a7f)), closes [#1558](https://github.com/lifekit-hq/finance-sentry/issues/1558)
* **research:** evaluate price_drawdown and price_return per quarter or year ([#1552](https://github.com/lifekit-hq/finance-sentry/issues/1552)) ([c1f0b76](https://github.com/lifekit-hq/finance-sentry/commit/c1f0b76b365db8809dd6ece49a58b75ab3b8264c))
* **research:** keep AVOID with a trend-only note and compute valuation IsStale from price age ([#1535](https://github.com/lifekit-hq/finance-sentry/issues/1535)) ([6ebedac](https://github.com/lifekit-hq/finance-sentry/commit/6ebedace4a7f2b2619af39e46b00a3a8676a7504))
* **research:** let theme attention retries converge and stop duplicate long-running Hangfire runs ([#1555](https://github.com/lifekit-hq/finance-sentry/issues/1555)) ([d3aaf43](https://github.com/lifekit-hq/finance-sentry/commit/d3aaf43866b8ab3b42c430deb17f8bf31a5cb069))
* **research:** log ThemeAttentionRefreshJob failures with job and step, and ease GDELT throttling ([#1547](https://github.com/lifekit-hq/finance-sentry/issues/1547)) ([2233b3a](https://github.com/lifekit-hq/finance-sentry/commit/2233b3aa0dc22d3ca471ec2173a54f42ee073f4c))
* **research:** pace the sec-edgar client under the SEC rate limit so fundamentals fetches stop tripping the circuit breaker ([#1521](https://github.com/lifekit-hq/finance-sentry/issues/1521)) ([#1536](https://github.com/lifekit-hq/finance-sentry/issues/1536)) ([e1fd581](https://github.com/lifekit-hq/finance-sentry/commit/e1fd58173d92bf83f6c6468c37a3b319da33e89a))
* **research:** record a no-change thesis review on the thesis event trail ([#1553](https://github.com/lifekit-hq/finance-sentry/issues/1553)) ([782cc9f](https://github.com/lifekit-hq/finance-sentry/commit/782cc9f39f22aabf8fff15dbfc854980fdf6cdcf))


### Refactoring

* **alerts:** fold the Liquidity module into Alerts ([#1531](https://github.com/lifekit-hq/finance-sentry/issues/1531)) ([#1539](https://github.com/lifekit-hq/finance-sentry/issues/1539)) ([84381c5](https://github.com/lifekit-hq/finance-sentry/commit/84381c58f5ca2cc4b698f1bc8c4833b50fdce3cf))


### Documentation

* add CONTEXT.md domain glossary ([#1542](https://github.com/lifekit-hq/finance-sentry/issues/1542)) ([#1545](https://github.com/lifekit-hq/finance-sentry/issues/1545)) ([7b54004](https://github.com/lifekit-hq/finance-sentry/commit/7b5400468a8cbc4b5ae7f0a51c9803b1e62692d6))
* **readme:** list the real verdict words instead of Buy, Hold, Avoid ([#1551](https://github.com/lifekit-hq/finance-sentry/issues/1551)) ([49f9a48](https://github.com/lifekit-hq/finance-sentry/commit/49f9a4842102166cfad58a5453997fc74314f303))
* **specs:** set 859 web-push status to Implemented to match app-state ([#1530](https://github.com/lifekit-hq/finance-sentry/issues/1530)) ([#1538](https://github.com/lifekit-hq/finance-sentry/issues/1538)) ([5bb4088](https://github.com/lifekit-hq/finance-sentry/commit/5bb4088b00feef2253753bb3cc2861bcf473114a))

## [1.22.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.21.0...v1.22.0) (2026-11-22)


### Features

* **agent:** Ledger records every call through propose_recommendation ([#1519](https://github.com/lifekit-hq/finance-sentry/issues/1519)) ([dd004a8](https://github.com/lifekit-hq/finance-sentry/commit/dd004a8be13df42cbdaa31ee5e2c1079b4ecb6b6))
* **alerts:** keep MarketStructure and NewsCluster out of the in-app feed ([#1515](https://github.com/lifekit-hq/finance-sentry/issues/1515)) ([ab249d0](https://github.com/lifekit-hq/finance-sentry/commit/ab249d0a6a2bb8e0b2bc408e3e3930589c9d5be9))
* **frontend:** put login, access-denied, mcp-connect, privacy and terms on cmn-page ([#1464](https://github.com/lifekit-hq/finance-sentry/issues/1464)) ([6614cea](https://github.com/lifekit-hq/finance-sentry/commit/6614ceac640f42051a001f1942f95ce4111cce97))
* **frontend:** show book vs S&P 500 on Home since inception and over 3 months ([#1512](https://github.com/lifekit-hq/finance-sentry/issues/1512)) ([31f3844](https://github.com/lifekit-hq/finance-sentry/commit/31f3844478fd8aef3eb23d03e85eaf32003831e1))
* **radar:** show the risk picture on the brokerage panel ([#1514](https://github.com/lifekit-hq/finance-sentry/issues/1514)) ([6df40d3](https://github.com/lifekit-hq/finance-sentry/commit/6df40d32479a5965fb03c6ff7c153d7edd8c8b12))


### Bug Fixes

* **docker:** pin libxml2 to the CVE-2026-86144 fix in the frontend image ([#1524](https://github.com/lifekit-hq/finance-sentry/issues/1524)) ([e31677c](https://github.com/lifekit-hq/finance-sentry/commit/e31677cafaf92eb9300acc7da4d726e6bc2fe192))
* **research:** one advice engine for rebalancing and cash deployment ([#1513](https://github.com/lifekit-hq/finance-sentry/issues/1513)) ([9d78326](https://github.com/lifekit-hq/finance-sentry/commit/9d78326abbeb48231ebb6ad4b3a87a294058e3e8))


### Refactoring

* **mcp:** remove ad-hoc analytics query tool and the Analytics module ([#1520](https://github.com/lifekit-hq/finance-sentry/issues/1520)) ([46a71f4](https://github.com/lifekit-hq/finance-sentry/commit/46a71f4827a1da298088cee7087d613779b3b770))

## [1.21.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.20.0...v1.21.0) (2026-11-19)


### Features

* **brokerage-sync:** persist Flex listing exchange and report it in verdict coverage audit ([#1457](https://github.com/lifekit-hq/finance-sentry/issues/1457)) ([5ad3df4](https://github.com/lifekit-hq/finance-sentry/commit/5ad3df4cee57b14c3d917621c0adb93db912a50e))
* **docker:** persist SEC_EDGAR_CONTACT from a repository variable into .env.deploy ([#1447](https://github.com/lifekit-hq/finance-sentry/issues/1447)) ([ac4b177](https://github.com/lifekit-hq/finance-sentry/commit/ac4b177d00fec8185b149e000258f09f325f4fe2))
* **frontend:** adopt swipe actions on alert and watchlist rows ([#1421](https://github.com/lifekit-hq/finance-sentry/issues/1421)) ([f9f58a8](https://github.com/lifekit-hq/finance-sentry/commit/f9f58a87c2fd317582626a529a02bc5652acce40))
* **frontend:** enforce the screen gates on accounts and transactions ([#1442](https://github.com/lifekit-hq/finance-sentry/issues/1442)) ([f77a5fe](https://github.com/lifekit-hq/finance-sentry/commit/f77a5fe37b0ebeb15097454e4adcbcb19c7eb93a))
* **frontend:** enforce the screen gates on flow-breakdown ([#1440](https://github.com/lifekit-hq/finance-sentry/issues/1440)) ([674095a](https://github.com/lifekit-hq/finance-sentry/commit/674095a01de8521cce41206b7dcef19f597b02a2))
* **frontend:** enforce the screen gates on the asset dossier route ([#1452](https://github.com/lifekit-hq/finance-sentry/issues/1452)) ([4ae14ff](https://github.com/lifekit-hq/finance-sentry/commit/4ae14ffbd4a596f53bac9c312b7ead05a61a88a7))
* **frontend:** enforce the screen gates on the construction route ([#1462](https://github.com/lifekit-hq/finance-sentry/issues/1462)) ([456462b](https://github.com/lifekit-hq/finance-sentry/commit/456462b3556c79ee69e788d24e2d8b6763430fb9))
* **frontend:** enforce the screen gates on the dashboard ([#1448](https://github.com/lifekit-hq/finance-sentry/issues/1448)) ([5c1b703](https://github.com/lifekit-hq/finance-sentry/commit/5c1b703f33f2985d2c8d10887abaa8ccec1557f1))
* **harness:** add PreToolUse/PostToolUse hooks with both-direction tests ([#1475](https://github.com/lifekit-hq/finance-sentry/issues/1475)) ([c99c393](https://github.com/lifekit-hq/finance-sentry/commit/c99c393947d310754959602d818d37105343b836))
* **harness:** CI check requires a Baselines section when a screen baseline PNG changes ([#1500](https://github.com/lifekit-hq/finance-sentry/issues/1500)) ([e1b2241](https://github.com/lifekit-hq/finance-sentry/commit/e1b22413e863fea7cbcc962c6e92354e31b45e40))
* **harness:** enforce single shared money pipe with ESLint ([#1498](https://github.com/lifekit-hq/finance-sentry/issues/1498)) ([16c96a7](https://github.com/lifekit-hq/finance-sentry/commit/16c96a7c8150250031f9b45fd265c393d029cf52))
* **harness:** ESLint rule keeps *.utils.ts as static classes with a sibling spec ([#1497](https://github.com/lifekit-hq/finance-sentry/issues/1497)) ([aaeafcf](https://github.com/lifekit-hq/finance-sentry/commit/aaeafcf2b55faade56a94c61ad37d2dbc3c06b72))
* **harness:** ESLint rule keeps custom providers extracted into core/providers ([#1499](https://github.com/lifekit-hq/finance-sentry/issues/1499)) ([ba96b88](https://github.com/lifekit-hq/finance-sentry/commit/ba96b885a005ca8022d656a28fa00b15492945db))
* **harness:** ESLint rule keeps interfaces, enums and exported consts out of component and service files ([#1496](https://github.com/lifekit-hq/finance-sentry/issues/1496)) ([481cfde](https://github.com/lifekit-hq/finance-sentry/commit/481cfde73ed7195229f21ca26f28c4b9c9b598a0))
* **harness:** freeze no-mistakes version and per-step models in gate contract ([#1502](https://github.com/lifekit-hq/finance-sentry/issues/1502)) ([7068807](https://github.com/lifekit-hq/finance-sentry/commit/7068807d1f18ce1c13a40a0d55b0ba2c8214de97))
* **harness:** Stop hook refuses the turn on a red diff-scoped build ([#1476](https://github.com/lifekit-hq/finance-sentry/issues/1476)) ([aef82f7](https://github.com/lifekit-hq/finance-sentry/commit/aef82f7ba56f15628f7428a3b559c6aae8ba5413))
* **research:** per-symbol audit bars, fund kind and failed dossier sections ([#1455](https://github.com/lifekit-hq/finance-sentry/issues/1455)) ([d3ff54a](https://github.com/lifekit-hq/finance-sentry/commit/d3ff54a130cd113602ce5eca8d5bf565685f1d4b))


### Bug Fixes

* **research:** price breach opens a thesis review, never an Exit ([#1510](https://github.com/lifekit-hq/finance-sentry/issues/1510)) ([3bcd938](https://github.com/lifekit-hq/finance-sentry/commit/3bcd938992617fafd8f656951060d5b206a05426))
* **research:** require an email contact for the SEC EDGAR User-Agent ([#1444](https://github.com/lifekit-hq/finance-sentry/issues/1444)) ([6204aa9](https://github.com/lifekit-hq/finance-sentry/commit/6204aa91d1150714ca0dc34f471eec2d3c842d8e))
* **research:** retry GDELT throttles and log terminal job failures ([#1449](https://github.com/lifekit-hq/finance-sentry/issues/1449)) ([a9ad1aa](https://github.com/lifekit-hq/finance-sentry/commit/a9ad1aaf281d1af27274fd6598111e1020fb6c34))


### Documentation

* **harness:** cut AGENTS.md to a table of contents ([#1473](https://github.com/lifekit-hq/finance-sentry/issues/1473)) ([769cdc8](https://github.com/lifekit-hq/finance-sentry/commit/769cdc854c035378bed1b3db88e7b10be68b1ca9))
* **harness:** declare gate rigor lanes by stake and test the lane table ([#1504](https://github.com/lifekit-hq/finance-sentry/issues/1504)) ([63aa61a](https://github.com/lifekit-hq/finance-sentry/commit/63aa61a054aa1f89479ae71ff5ee97beda3afaaa))
* **harness:** state the scoped test rerun rule in the gate contract ([#1503](https://github.com/lifekit-hq/finance-sentry/issues/1503)) ([f0c1a93](https://github.com/lifekit-hq/finance-sentry/commit/f0c1a931d1cc9f0876bd25ad8b1f42e7d1eb2a8e))
* **harness:** turn constitution "automatic block" rules into checks or guidance ([#1509](https://github.com/lifekit-hq/finance-sentry/issues/1509)) ([4c16d6f](https://github.com/lifekit-hq/finance-sentry/commit/4c16d6f81979bb5beb8a5707728d12e66572476b))
* **ledger:** point the A2A envelope at the shared persona block ([#1459](https://github.com/lifekit-hq/finance-sentry/issues/1459)) ([#1461](https://github.com/lifekit-hq/finance-sentry/issues/1461)) ([f80e958](https://github.com/lifekit-hq/finance-sentry/commit/f80e95845d2877404439ae8b42f16764509692f5))
* **ledger:** route dev-class problems through the shared intake door ([#1451](https://github.com/lifekit-hq/finance-sentry/issues/1451)) ([151aff3](https://github.com/lifekit-hq/finance-sentry/commit/151aff3f7fbbba46c59c8f517d1a3badaf8900a2))
* split harness backend/frontend rules into path-scoped .claude/rules files ([#1474](https://github.com/lifekit-hq/finance-sentry/issues/1474)) ([29a8a7b](https://github.com/lifekit-hq/finance-sentry/commit/29a8a7ba4442d2a4eb331c3bd46962c4c3eda347))

## [1.20.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.19.0...v1.20.0) (2026-11-16)


### Features

* **agent:** format Ledger proactive messages with the shared typed schema ([#1377](https://github.com/lifekit-hq/finance-sentry/issues/1377)) ([5ba0d62](https://github.com/lifekit-hq/finance-sentry/commit/5ba0d626f9ab1ad70abedde5917c2441a885db29))
* **companion:** deliver severe intraday moves immediately while routine signals ride the pulse ([#1402](https://github.com/lifekit-hq/finance-sentry/issues/1402)) ([b808af1](https://github.com/lifekit-hq/finance-sentry/commit/b808af17e5e3b590af42ae53083670e39fb71dde))
* **frontend:** adopt lifekit-common 5.0.0 ([#1395](https://github.com/lifekit-hq/finance-sentry/issues/1395)) ([868d1af](https://github.com/lifekit-hq/finance-sentry/commit/868d1af504b225861e10396aee1920ca7602874c))
* **frontend:** adopt pull to refresh on the tab roots ([#1410](https://github.com/lifekit-hq/finance-sentry/issues/1410)) ([6d49866](https://github.com/lifekit-hq/finance-sentry/commit/6d498660b382595da885b9385e18b5de293621ff))
* **frontend:** fact tiles on the holding detail, with Why it moved as tiles ([#1418](https://github.com/lifekit-hq/finance-sentry/issues/1418)) ([b5714b0](https://github.com/lifekit-hq/finance-sentry/commit/b5714b0fab3108ee717f38c01b9ff846b4659bfe))
* **frontend:** move the alerts screen onto the shared page layer ([#1371](https://github.com/lifekit-hq/finance-sentry/issues/1371)) ([6575c9d](https://github.com/lifekit-hq/finance-sentry/commit/6575c9d3088c65fd5e1efa21fefc8cfbb55fb15c))
* **frontend:** move What's new onto the lifekit-common library version ([#1409](https://github.com/lifekit-hq/finance-sentry/issues/1409)) ([137a4a1](https://github.com/lifekit-hq/finance-sentry/commit/137a4a12ab609c188b45df87462f8cb7437c77ff))
* **frontend:** open the holding detail on a verdict-first header ([#1366](https://github.com/lifekit-hq/finance-sentry/issues/1366)) ([14b0e8b](https://github.com/lifekit-hq/finance-sentry/commit/14b0e8b381fcb1180054a76d3005ccb73c16266d))
* **frontend:** put budgets on cmn-page overview and enforce its screen gate ([#1370](https://github.com/lifekit-hq/finance-sentry/issues/1370)) ([dadf8bd](https://github.com/lifekit-hq/finance-sentry/commit/dadf8bd3e65774b1b4e92cb19a53c48b96612ff5))
* **frontend:** put the decisions queue on cmn-page and cmn-prose ([#1369](https://github.com/lifekit-hq/finance-sentry/issues/1369)) ([ec97abf](https://github.com/lifekit-hq/finance-sentry/commit/ec97abf3a18eda3ecea1730aa2f7a10d422fe7bf))
* **ledger:** persona runs the thesis loop itself, no owner confirm step ([#1385](https://github.com/lifekit-hq/finance-sentry/issues/1385)) ([320a49a](https://github.com/lifekit-hq/finance-sentry/commit/320a49a67e304ad18fbf0e5032468806d04e7b50))
* **mcp:** let Ledger write theses, candidates and the watchlist directly, with an origin audit trail ([#1383](https://github.com/lifekit-hq/finance-sentry/issues/1383)) ([d23ed26](https://github.com/lifekit-hq/finance-sentry/commit/d23ed26065ea1e52fda514417327e4218a933a84))
* **portfolio-construction:** gap mode - current book vs constructed target ([#1393](https://github.com/lifekit-hq/finance-sentry/issues/1393)) ([bf7ef51](https://github.com/lifekit-hq/finance-sentry/commit/bf7ef51c75720337089267d81080df7881a9b43e))
* **research:** 63-day return correlation of a candidate to the top holdings and the book, with a D1 add-rule penalty input ([#558](https://github.com/lifekit-hq/finance-sentry/issues/558) stage 2) ([#1384](https://github.com/lifekit-hq/finance-sentry/issues/1384)) ([4b4d754](https://github.com/lifekit-hq/finance-sentry/commit/4b4d754425b46a426b255fc714d2f15a0048c113))
* **research:** add coverage universe with deterministic add/remove rules and MCP read tools ([#1387](https://github.com/lifekit-hq/finance-sentry/issues/1387)) ([8b3f2ab](https://github.com/lifekit-hq/finance-sentry/commit/8b3f2abe8bcb16fc6ffbfd9e135539d17635b2b7))
* **research:** add free cash flow, capex and ROE to get_fundamentals ([#1379](https://github.com/lifekit-hq/finance-sentry/issues/1379)) ([19f54bb](https://github.com/lifekit-hq/finance-sentry/commit/19f54bbbd6844aedf1459cb68c50d2c40cee22e4))
* **research:** add fundamentals, relative-strength and dated-catalyst screens nominating into the candidate path ([#1390](https://github.com/lifekit-hq/finance-sentry/issues/1390)) ([530c62c](https://github.com/lifekit-hq/finance-sentry/commit/530c62cd593fc57875d58e404b7f51b50e279cf6))
* **research:** add get_comps_valuation trading-comps MCP tool ([#1398](https://github.com/lifekit-hq/finance-sentry/issues/1398)) ([f0befef](https://github.com/lifekit-hq/finance-sentry/commit/f0befef7d62c2b5e84f3748a7cba0c547f8d36e9))
* **research:** add get_dcf_valuation MCP tool ([#1403](https://github.com/lifekit-hq/finance-sentry/issues/1403)) ([f183504](https://github.com/lifekit-hq/finance-sentry/commit/f183504923b786ea740636662f058c542be4cb40))
* **research:** add propose-then-confirm path for thesis promotion and revision ([#1406](https://github.com/lifekit-hq/finance-sentry/issues/1406)) ([89b4ed9](https://github.com/lifekit-hq/finance-sentry/commit/89b4ed914c01fd2bf643f4190177b85fa1d63427))
* **research:** add return on invested capital to get_fundamentals ([#1420](https://github.com/lifekit-hq/finance-sentry/issues/1420)) ([a29b95a](https://github.com/lifekit-hq/finance-sentry/commit/a29b95a5cf4947a229e572fa875925604f4dc041))
* **research:** attribute coverage grades to the add rule that fired as well as the screen tag ([#1407](https://github.com/lifekit-hq/finance-sentry/issues/1407)) ([c14b513](https://github.com/lifekit-hq/finance-sentry/commit/c14b5133fd1feabe14858c2e13b18bfede4e2b33))
* **research:** carry scorecard and decision note into promoted thesis ([#1380](https://github.com/lifekit-hq/finance-sentry/issues/1380)) ([9ce93b5](https://github.com/lifekit-hq/finance-sentry/commit/9ce93b55326384f78bae0b3f7814495e770298b8))
* **research:** daily 8-K catalyst scan and GDELT theme attention measure ([#1392](https://github.com/lifekit-hq/finance-sentry/issues/1392)) ([28d5fb5](https://github.com/lifekit-hq/finance-sentry/commit/28d5fb53070dfb462d3fb38c055cac0d4f2b452b))
* **research:** ETF verdicts by look-through of top 10 holdings ([#1399](https://github.com/lifekit-hq/finance-sentry/issues/1399)) ([ebbee47](https://github.com/lifekit-hq/finance-sentry/commit/ebbee47be5e5f97434bd930ae5a353a809023315))
* **research:** grade the coverage list against the S&P 500 on the Ledger scoreboard ([#1388](https://github.com/lifekit-hq/finance-sentry/issues/1388)) ([85646a4](https://github.com/lifekit-hq/finance-sentry/commit/85646a414073a2c735a8415b8bba79cdb8211829))
* **research:** holding detail price block with period tabs and S&P 500 overlay ([#1411](https://github.com/lifekit-hq/finance-sentry/issues/1411)) ([8ee886c](https://github.com/lifekit-hq/finance-sentry/commit/8ee886ca6a470ddd8018c000d2e769f36405e02f))
* **research:** make an EDGAR ticker→CIK map outage loud instead of silently blinding fundamentals and thesis monitoring ([#1378](https://github.com/lifekit-hq/finance-sentry/issues/1378)) ([82a3288](https://github.com/lifekit-hq/finance-sentry/commit/82a328823054b7aafcc7c199d717304e78f7972e))
* **research:** narrative falsifiers on a thesis ([#1391](https://github.com/lifekit-hq/finance-sentry/issues/1391)) ([b505449](https://github.com/lifekit-hq/finance-sentry/commit/b505449d2fa5c82060270026df14635cdb42afe0))
* **research:** owner confirm surface for thesis revisions in the SPA ([#1408](https://github.com/lifekit-hq/finance-sentry/issues/1408)) ([2541e2a](https://github.com/lifekit-hq/finance-sentry/commit/2541e2ad2d8a45e2230a7b69de13be55de5f24d9))
* **research:** pin the S&P 500 horizon, drop specs 026-029, align the Ledger persona with the model rulings ([#1404](https://github.com/lifekit-hq/finance-sentry/issues/1404)) ([a32592c](https://github.com/lifekit-hq/finance-sentry/commit/a32592c61ce3a8379dd168e1eae2361bc10790cf))
* **research:** raise ThesisReviewDue and CandidateReviewDue notices when a name deserves a fresh look ([#1381](https://github.com/lifekit-hq/finance-sentry/issues/1381)) ([650b617](https://github.com/lifekit-hq/finance-sentry/commit/650b617fdda7d81b1fe89a8e2d250fc68df1c805))
* **research:** reference universe as data with weekly refresh and get_reference_universe MCP tool ([#1386](https://github.com/lifekit-hq/finance-sentry/issues/1386)) ([fe21253](https://github.com/lifekit-hq/finance-sentry/commit/fe21253748843493528b335a658f876d28652148))
* **research:** research memo on coverage entrants and a held-names soft cap ([#1405](https://github.com/lifekit-hq/finance-sentry/issues/1405)) ([c1c0f7e](https://github.com/lifekit-hq/finance-sentry/commit/c1c0f7ed748598e422f6510edbbc9f22c515c655))
* **research:** review coverage-name events and add a disposition digest ([#1389](https://github.com/lifekit-hq/finance-sentry/issues/1389)) ([dca90c6](https://github.com/lifekit-hq/finance-sentry/commit/dca90c6e2a6b08a438aa039981b4c6207ed50db8))
* **research:** simple or detailed verdict display and a turns-BUY line on position rows ([#1373](https://github.com/lifekit-hq/finance-sentry/issues/1373)) ([336c61e](https://github.com/lifekit-hq/finance-sentry/commit/336c61e6662b3ef4363a839982da0b4029537787))
* **research:** verdict rules v2 with named WAITs and forward-P/E peer lens ([#1400](https://github.com/lifekit-hq/finance-sentry/issues/1400)) ([b3ffbf6](https://github.com/lifekit-hq/finance-sentry/commit/b3ffbf6ead3261a08f858fdf648f34389b24d3ba))
* **research:** verdict-coverage audit read for held and watched symbols ([#1413](https://github.com/lifekit-hq/finance-sentry/issues/1413)) ([#1422](https://github.com/lifekit-hq/finance-sentry/issues/1422)) ([344d298](https://github.com/lifekit-hq/finance-sentry/commit/344d29833e1615f01300dfba6c83df8464c5e398))
* **wealth:** stated Ireland tax profile, encrypted and audited, in get_financial_profile ([#1401](https://github.com/lifekit-hq/finance-sentry/issues/1401)) ([05db1b3](https://github.com/lifekit-hq/finance-sentry/commit/05db1b3f386ea64c6e9c1cf45b1b45ac20f9cd9c))


### Bug Fixes

* **alerts:** notify a rebalance drift once per episode ([#1382](https://github.com/lifekit-hq/finance-sentry/issues/1382)) ([3a9645f](https://github.com/lifekit-hq/finance-sentry/commit/3a9645f80220c75352bc524aa6461d5180197042))
* **frontend:** keep ticker readable beside verdict chip on phone Accounts rows ([#1423](https://github.com/lifekit-hq/finance-sentry/issues/1423)) ([39e7be4](https://github.com/lifekit-hq/finance-sentry/commit/39e7be48f14b190c7547b38a47cf3d629d3bd1dc))
* **frontend:** pin libxslt to the CVE-2026-87636/CVE-2026-9947 fix in the serve image ([#1374](https://github.com/lifekit-hq/finance-sentry/issues/1374)) ([4d3a327](https://github.com/lifekit-hq/finance-sentry/commit/4d3a32730c4e4bc9dad5489bfdea40ec6319de43))
* **frontend:** render the shell before the session call resolves ([#1427](https://github.com/lifekit-hq/finance-sentry/issues/1427)) ([35aace1](https://github.com/lifekit-hq/finance-sentry/commit/35aace1f5c0d99a1f34f3ff6846746044fac869c))
* **mcp:** unblock MCP connect page, stdio sign-in and sync health false errors ([#1396](https://github.com/lifekit-hq/finance-sentry/issues/1396)) ([5bd9d27](https://github.com/lifekit-hq/finance-sentry/commit/5bd9d2749a1e401b367fd655e63c4b6d6fb56b60))
* **research:** say why a verdict is missing instead of hiding the card ([#1417](https://github.com/lifekit-hq/finance-sentry/issues/1417)) ([55de2af](https://github.com/lifekit-hq/finance-sentry/commit/55de2afb94bb821f23e4ff9e9a721013dba6bb70))


### Refactoring

* **frontend:** move remaining routed pages onto cmn-page ([#1394](https://github.com/lifekit-hq/finance-sentry/issues/1394)) ([01a4f31](https://github.com/lifekit-hq/finance-sentry/commit/01a4f3168c5d4edd43026eb6bc001f17754193f5))


### Documentation

* **research:** describe verdict rules, wait reasons and the coverage audit; pin every wait reason label ([#1424](https://github.com/lifekit-hq/finance-sentry/issues/1424)) ([d5b0926](https://github.com/lifekit-hq/finance-sentry/commit/d5b0926f1fd93ea983882efe7f9ef9991e05c9b1))

## [1.19.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.18.0...v1.19.0) (2026-11-09)


### Features

* **auth:** accept the fleet-agent identity next to the user scheme ([#1357](https://github.com/lifekit-hq/finance-sentry/issues/1357)) ([7dde876](https://github.com/lifekit-hq/finance-sentry/commit/7dde876fb538d7692e5fc5f4e1d6357d33ba03a9))
* **auth:** add user data export, privacy and terms pages, and informational-only labelling ([#1293](https://github.com/lifekit-hq/finance-sentry/issues/1293)) ([886637c](https://github.com/lifekit-hq/finance-sentry/commit/886637ca6701bae230cbd60e0c3cd16c0fd5576a))
* **auth:** audit trail for profile data and field-encryption primitive ([#1319](https://github.com/lifekit-hq/finance-sentry/issues/1319)) ([ee482d2](https://github.com/lifekit-hq/finance-sentry/commit/ee482d2aa589cdb1eef92349bed90eea5739e987))
* **bank-sync:** add detection_phrases table seeded from statement vocabulary ([#1288](https://github.com/lifekit-hq/finance-sentry/issues/1288)) ([1dd0c8e](https://github.com/lifekit-hq/finance-sentry/commit/1dd0c8e113b7df9146932b8805fa2706b17701ae))
* **bank-sync:** Home leads with a sparkline, full chart a tap away, and icons on "Why it moved" ([#1353](https://github.com/lifekit-hq/finance-sentry/issues/1353)) ([30e4a33](https://github.com/lifekit-hq/finance-sentry/commit/30e4a331e75747fc6276d2f8cbe4e68f76ec3570))
* **bank-sync:** show connection details from the accounts menu ([#1307](https://github.com/lifekit-hq/finance-sentry/issues/1307)) ([25b5b4e](https://github.com/lifekit-hq/finance-sentry/commit/25b5b4e96c5123bb941348fbfe48c2ad2a62b6bc))
* **budgets:** rework Budgets into history-filled monthly estimates ([#1309](https://github.com/lifekit-hq/finance-sentry/issues/1309)) ([82279e0](https://github.com/lifekit-hq/finance-sentry/commit/82279e0a842b2b5a1e2535b223665616f6f3684d))
* **companion:** batch MarketStructure and NewsCluster signals into the ledger-pulse ([#1296](https://github.com/lifekit-hq/finance-sentry/issues/1296)) ([85b26be](https://github.com/lifekit-hq/finance-sentry/commit/85b26be8d265592de309eb6cca1ccae8a201c820))
* **frontend:** bump lifekit-common to 4.4.2 and wire the screen check, route scan and baselines ([#1350](https://github.com/lifekit-hq/finance-sentry/issues/1350)) ([81a4828](https://github.com/lifekit-hq/finance-sentry/commit/81a482801010d919f9ec511a1abeccc7f742bb68))
* **frontend:** phone fixes for the ledger queue, dossier chart, watchlist first run and keyboards ([#1354](https://github.com/lifekit-hq/finance-sentry/issues/1354)) ([e479373](https://github.com/lifekit-hq/finance-sentry/commit/e47937365447c60efaaccec1ca6a8050c1eb9b91))
* **frontend:** put events and decision detail on cmn-page ([#1360](https://github.com/lifekit-hq/finance-sentry/issues/1360)) ([eded70a](https://github.com/lifekit-hq/finance-sentry/commit/eded70acef1839f5623a1d28ffde4c78df645028))
* **frontend:** put settings and people on cmn-page ([#1361](https://github.com/lifekit-hq/finance-sentry/issues/1361)) ([9fc047f](https://github.com/lifekit-hq/finance-sentry/commit/9fc047f8cdf8577b7168bc4d3c9817e6e36aef4c))
* **frontend:** put subscriptions and watchlist on cmn-page ([#1359](https://github.com/lifekit-hq/finance-sentry/issues/1359)) ([c040ef4](https://github.com/lifekit-hq/finance-sentry/commit/c040ef4300d97552118fd3ee0beb3cb720eac5f8))
* **holdings:** show Accounts performance panel as four rows with a disclosure ([#1303](https://github.com/lifekit-hq/finance-sentry/issues/1303)) ([6d7500c](https://github.com/lifekit-hq/finance-sentry/commit/6d7500ca5f0b9bbc16a7b2922a81dae3b25531a6))
* **holdings:** show realized and unrealized P&L on capital, with QQQ, in the brokerage performance panel ([#1314](https://github.com/lifekit-hq/finance-sentry/issues/1314)) ([128c0c5](https://github.com/lifekit-hq/finance-sentry/commit/128c0c57957df106c0755a73746c95e87bdfa231))
* **portfolio-construction:** apply IPS sector exclusions using scorecard sector data ([#1334](https://github.com/lifekit-hq/finance-sentry/issues/1334)) ([e9412a5](https://github.com/lifekit-hq/finance-sentry/commit/e9412a5b0e5d46fc779bca4647846fc4606aaf55))
* **portfolio-construction:** ranked universe screen with verdicts and suggested weights ([#1313](https://github.com/lifekit-hq/finance-sentry/issues/1313)) ([52b1355](https://github.com/lifekit-hq/finance-sentry/commit/52b1355273cc42b11b8d18f187d2d9c03727ad69))
* **radar:** make thesis symbols a Radar universe source ([#1330](https://github.com/lifekit-hq/finance-sentry/issues/1330)) ([66fedb7](https://github.com/lifekit-hq/finance-sentry/commit/66fedb7842309a0f9a22f612c67250304b58c67e))
* **research:** derive gross margin from revenue less cost of revenue when no GrossProfit is reported ([#1327](https://github.com/lifekit-hq/finance-sentry/issues/1327)) ([483180c](https://github.com/lifekit-hq/finance-sentry/commit/483180c690bc64d8c5abb165c8251f472b58299e))
* **research:** interactive price chart on the asset dossier ([#1317](https://github.com/lifekit-hq/finance-sentry/issues/1317)) ([a5e6f9f](https://github.com/lifekit-hq/finance-sentry/commit/a5e6f9fbc7b312b9a9191c9acd5acce71bb7409d))
* **research:** Irish disposal-tax context per position (CGT, exit tax) ([#1318](https://github.com/lifekit-hq/finance-sentry/issues/1318)) ([0441bec](https://github.com/lifekit-hq/finance-sentry/commit/0441bec70ad032832f788a8f6af39e5548e74d74))
* **research:** link notable price moves to news and Radar signals on the asset dossier ([#1305](https://github.com/lifekit-hq/finance-sentry/issues/1305)) ([857e3b6](https://github.com/lifekit-hq/finance-sentry/commit/857e3b6b35f5c516608f9cd2061cf0f2942496e1))
* **research:** per-share verdict block on asset page and verdict chips on Accounts rows ([#1294](https://github.com/lifekit-hq/finance-sentry/issues/1294)) ([69259ff](https://github.com/lifekit-hq/finance-sentry/commit/69259fff92b8fc9eeecd3757000990bc6ebbd26c))
* **subscriptions:** alert when a detected subscription's price goes up ([#1302](https://github.com/lifekit-hq/finance-sentry/issues/1302)) ([daf2f33](https://github.com/lifekit-hq/finance-sentry/commit/daf2f338c9658fc3d1b7a86fbfd4162f8cdfbdf8))
* **subscriptions:** return the exchange-rate insight as a data-gated widget ([#1311](https://github.com/lifekit-hq/finance-sentry/issues/1311)) ([c00be50](https://github.com/lifekit-hq/finance-sentry/commit/c00be50c38cc1315dc8f97fbd6e6b7f7712ab43e))
* **subscriptions:** show merchant logos on subscription and installment rows ([#1304](https://github.com/lifekit-hq/finance-sentry/issues/1304)) ([ae9172f](https://github.com/lifekit-hq/finance-sentry/commit/ae9172ffb3b269fbaba105e2ee2f8a18dae88747))
* **wealth:** add career-money timeline and scenario projection ([#1329](https://github.com/lifekit-hq/finance-sentry/issues/1329)) ([65fb97c](https://github.com/lifekit-hq/finance-sentry/commit/65fb97c842aca1b5aa70b3d07c6c657754eedd07))
* **wealth:** add repair-net-worth-history verb for the July 2026 history (R1) ([#1289](https://github.com/lifekit-hq/finance-sentry/issues/1289)) ([f9a5a3f](https://github.com/lifekit-hq/finance-sentry/commit/f9a5a3fa606c6fda1106b38cdac859b4ad7e1945))
* **wealth:** burn, savings rate and runway read ([#454](https://github.com/lifekit-hq/finance-sentry/issues/454)) ([#1315](https://github.com/lifekit-hq/finance-sentry/issues/1315)) ([64fc05e](https://github.com/lifekit-hq/finance-sentry/commit/64fc05e01271907a33cec17c9620f08ed4ce2e14))
* **wealth:** declared income sources, encrypted and audited ([#1328](https://github.com/lifekit-hq/finance-sentry/issues/1328)) ([075589f](https://github.com/lifekit-hq/finance-sentry/commit/075589f9a42b5f1896a7d932e8f20f6696872846))
* **wealth:** financial-profile read surface and risk-capacity indicator ([#1331](https://github.com/lifekit-hq/finance-sentry/issues/1331)) ([f5bc5a2](https://github.com/lifekit-hq/finance-sentry/commit/f5bc5a286373610beb896d584e27832347245f51))
* **wealth:** track IPS goals against net worth and savings ([#1316](https://github.com/lifekit-hq/finance-sentry/issues/1316)) ([bd7d538](https://github.com/lifekit-hq/finance-sentry/commit/bd7d538359a8c1c6a918f563c9f905633325e3f4))


### Bug Fixes

* **bank-sync:** drop the redundant "invested" from dashboard allocation and chart labels ([#1347](https://github.com/lifekit-hq/finance-sentry/issues/1347)) ([787398d](https://github.com/lifekit-hq/finance-sentry/commit/787398d0e4e51218e53e3a6825f0ada22c96bb37))
* **bank-sync:** fold Home's exchange-rates line into the Change total ([#1298](https://github.com/lifekit-hq/finance-sentry/issues/1298)) ([d5ab724](https://github.com/lifekit-hq/finance-sentry/commit/d5ab72455cbc3dddbc8b3f5a8f207f7fa80192cb))
* **bank-sync:** keep the brokerage and crypto performance panels closed until opened ([#1348](https://github.com/lifekit-hq/finance-sentry/issues/1348)) ([98af517](https://github.com/lifekit-hq/finance-sentry/commit/98af5173ea1ef261f12ec88b878bacb5472579eb))
* **bank-sync:** re-key owner-specific counterparties to the owner ([#1287](https://github.com/lifekit-hq/finance-sentry/issues/1287)) ([aaf42f9](https://github.com/lifekit-hq/finance-sentry/commit/aaf42f9397f9f94c1ed4ea26c36c27d539dd55a3))
* **bank-sync:** start coverage holes at the first quiet week and treat them as missing data in spend readers ([#1338](https://github.com/lifekit-hq/finance-sentry/issues/1338)) ([41c867a](https://github.com/lifekit-hq/finance-sentry/commit/41c867a8484edc517d2cf4f76e2e12f14c9feb97))
* **budgets:** stop applying the owner's Sep/Oct 2026 exclusion to every user ([#1326](https://github.com/lifekit-hq/finance-sentry/issues/1326)) ([32d02cf](https://github.com/lifekit-hq/finance-sentry/commit/32d02cfacb124934b3352f363cb96cf5b2ea35d2))
* **research:** label the position verdict chip as informational, not advice ([#1312](https://github.com/lifekit-hq/finance-sentry/issues/1312)) ([c23eff6](https://github.com/lifekit-hq/finance-sentry/commit/c23eff6681d0e34ee7c9f22945ab24f7089a9f05))
* **research:** name missed bars in WAIT verdict, follow dossier symbol changes, log section failures ([#1286](https://github.com/lifekit-hq/finance-sentry/issues/1286)) ([daae04c](https://github.com/lifekit-hq/finance-sentry/commit/daae04ccb01af1f4cb5125329ea1322dc0271cef))
* **wealth:** guard net-worth history against a repeated carried zero and a frozen quote ([#1284](https://github.com/lifekit-hq/finance-sentry/issues/1284)) ([5dedaa5](https://github.com/lifekit-hq/finance-sentry/commit/5dedaa500ab276a29503e9565696ec69564cb1dd)), closes [#1283](https://github.com/lifekit-hq/finance-sentry/issues/1283)


### Refactoring

* **bank-sync:** move Inzhur connect store load state onto withAsyncStatus ([#951](https://github.com/lifekit-hq/finance-sentry/issues/951)) ([#1297](https://github.com/lifekit-hq/finance-sentry/issues/1297)) ([779237e](https://github.com/lifekit-hq/finance-sentry/commit/779237ebc78c575fe85d2e639a52edab20d25eea))
* **frontend:** load the TrueLayer bank list with rxResource ([#1337](https://github.com/lifekit-hq/finance-sentry/issues/1337)) ([0b7735d](https://github.com/lifekit-hq/finance-sentry/commit/0b7735de1274e5c7eb4574b4bd3239d23125a3e5))
* **frontend:** move auth, IBKR connect and TrueLayer picker load state onto platform async primitives ([#1333](https://github.com/lifekit-hq/finance-sentry/issues/1333)) ([3e394c5](https://github.com/lifekit-hq/finance-sentry/commit/3e394c5ac43315a337af4412f00bb10cecfa14f8))


### Documentation

* **design:** add the money design pattern page ([#1342](https://github.com/lifekit-hq/finance-sentry/issues/1342)) ([ec319b1](https://github.com/lifekit-hq/finance-sentry/commit/ec319b19b1945a087308cde2d59f532c4174c183)), closes [#1339](https://github.com/lifekit-hq/finance-sentry/issues/1339)
* name license holder and add security email fallback ([#1300](https://github.com/lifekit-hq/finance-sentry/issues/1300)) ([5abe640](https://github.com/lifekit-hq/finance-sentry/commit/5abe6400ddfa1a5044ff87c6299d0c9570f2d92b))
* **ops:** refresh database backup and data export guides ([#1332](https://github.com/lifekit-hq/finance-sentry/issues/1332)) ([3a88df5](https://github.com/lifekit-hq/finance-sentry/commit/3a88df543ed04baa6a4b1f0b38744ddaed03b237))

## [1.18.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.17.0...v1.18.0) (2026-11-02)


### Features

* **bank-sync:** add payday transfer figure to the cash-flow page ([#1276](https://github.com/lifekit-hq/finance-sentry/issues/1276)) ([18182ca](https://github.com/lifekit-hq/finance-sentry/commit/18182ca63cc4810dc06cdc0c0617108fbb6f0d60))
* **bank-sync:** move Transactions period and account filters into the filter sheet ([#1267](https://github.com/lifekit-hq/finance-sentry/issues/1267)) ([2c3a2a2](https://github.com/lifekit-hq/finance-sentry/commit/2c3a2a279fb2ff9262ae7b52696c4666699fe16d))
* **companion:** route low-value companion kinds to the digest ([#1275](https://github.com/lifekit-hq/finance-sentry/issues/1275)) ([d7c1a6d](https://github.com/lifekit-hq/finance-sentry/commit/d7c1a6d453679a8a78a8797cf416b3e176b57fbd))


### Documentation

* **agent:** state the Ledger daily-note path in the OpenClaw adapter ([#1271](https://github.com/lifekit-hq/finance-sentry/issues/1271)) ([67b959d](https://github.com/lifekit-hq/finance-sentry/commit/67b959df902b10a72bd5c048e2bb3162bdcf8413))

## [1.17.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.16.0...v1.17.0) (2026-10-26)


### Features

* **bank-sync:** add coverage sentinel for accounts whose spend goes quiet ([#1244](https://github.com/lifekit-hq/finance-sentry/issues/1244)) ([15a5631](https://github.com/lifekit-hq/finance-sentry/commit/15a56313d7a509fb574e9d51cd8004233885c802))
* **bank-sync:** classify AIB ATM cash lodgements as income ([#1246](https://github.com/lifekit-hq/finance-sentry/issues/1246)) ([62f5a2e](https://github.com/lifekit-hq/finance-sentry/commit/62f5a2e5f68615d28656adbd0a6043ee4a88395b))
* **bank-sync:** rework Home around why net worth moved and where it is ([#1191](https://github.com/lifekit-hq/finance-sentry/issues/1191)) ([5cd99db](https://github.com/lifekit-hq/finance-sentry/commit/5cd99dbe797190186aafaa9d11c038d836149c90))
* **bank-sync:** show the net-worth bridge waterfall on Home ([#1174](https://github.com/lifekit-hq/finance-sentry/issues/1174)) ([344fc59](https://github.com/lifekit-hq/finance-sentry/commit/344fc59a0c567fc5be873e63d2fcc04a25b8f80a))
* **brokerage-sync:** move IBKR Flex from shadow to active connection-health alerting ([#1167](https://github.com/lifekit-hq/finance-sentry/issues/1167)) ([73346bb](https://github.com/lifekit-hq/finance-sentry/commit/73346bba356ef17fc05cc664d43a02373d446628))
* **companion:** add a ledger correction log with MCP record and list tools ([#1176](https://github.com/lifekit-hq/finance-sentry/issues/1176)) ([2730678](https://github.com/lifekit-hq/finance-sentry/commit/27306780ec1f5a466e7618aa479c627fc8489548))
* **frontend:** adopt [@lifekit-hq](https://github.com/lifekit-hq) 4.0.0 and swap Home's donut for cmn-allocation-bar ([#1193](https://github.com/lifekit-hq/finance-sentry/issues/1193)) ([f2ae82c](https://github.com/lifekit-hq/finance-sentry/commit/f2ae82cde860dfce6a67d6c8f2f3d19447487bbc))
* **frontend:** retire the Investments tab; Accounts carries every position ([#1166](https://github.com/lifekit-hq/finance-sentry/issues/1166)) ([c054715](https://github.com/lifekit-hq/finance-sentry/commit/c0547150e1e484ebbaee8c4f13dd6c65d3541b3f))
* **holdings:** add Home Investments card, drop hero invested-change line ([#1165](https://github.com/lifekit-hq/finance-sentry/issues/1165)) ([0e3ae09](https://github.com/lifekit-hq/finance-sentry/commit/0e3ae09b4a4f5fc1c0a25b8a7ce102a3225efe90))
* **holdings:** fold contributed-vs-growth and growth-of-10,000 into one performance card ([#1236](https://github.com/lifekit-hq/finance-sentry/issues/1236)) ([6473d73](https://github.com/lifekit-hq/finance-sentry/commit/6473d7396a6746a3b6864a5de284523c52ddc243))
* **holdings:** show current and average price per unit for every holding ([#1207](https://github.com/lifekit-hq/finance-sentry/issues/1207)) ([4171993](https://github.com/lifekit-hq/finance-sentry/commit/41719937170249a26851c16791ca523f29e658c6))
* **ledger:** fit the chat to the screen with no outer scroll and a keyboard-aware pinned composer ([#1220](https://github.com/lifekit-hq/finance-sentry/issues/1220)) ([#1224](https://github.com/lifekit-hq/finance-sentry/issues/1224)) ([e450f50](https://github.com/lifekit-hq/finance-sentry/commit/e450f505d28b6782c43f09853864cb454eb30082))
* **mcp:** refuse Research writes to service tokens (Ledger proposes, owner decides) ([#1164](https://github.com/lifekit-hq/finance-sentry/issues/1164)) ([d62cc14](https://github.com/lifekit-hq/finance-sentry/commit/d62cc140a135df724e569ba265c57146b4c46e76))
* **wealth:** add monthly-income lens to the dashboard hero ([#1173](https://github.com/lifekit-hq/finance-sentry/issues/1173)) ([4958b1b](https://github.com/lifekit-hq/finance-sentry/commit/4958b1bff07b18bc463ce33c80657916b6038ebd))
* **wealth:** one projection-assumptions engine (M10/C8) for the 12-month and FIRE projections ([#1172](https://github.com/lifekit-hq/finance-sentry/issues/1172)) ([b6775d8](https://github.com/lifekit-hq/finance-sentry/commit/b6775d85e0b743ae6558a93efe0c8cd3e1e17b5b))
* **wealth:** wire the net-worth bridge (M5) behind GET /net-worth/bridge ([#1171](https://github.com/lifekit-hq/finance-sentry/issues/1171)) ([3f67d9a](https://github.com/lifekit-hq/finance-sentry/commit/3f67d9a741297d6a3660883469373c80caa20b42))


### Bug Fixes

* **alerts:** stop mobile horizontal overflow and close the sticky day-header gap ([#1254](https://github.com/lifekit-hq/finance-sentry/issues/1254)) ([8265171](https://github.com/lifekit-hq/finance-sentry/commit/82651712d6ad5864b11c1b43bf38f0a67b28ce40))
* **bank-sync:** add scoped recategorize move to re-sort ESKY rows from rent and utilities to travel ([#1240](https://github.com/lifekit-hq/finance-sentry/issues/1240)) ([99aa720](https://github.com/lifekit-hq/finance-sentry/commit/99aa720ac148bb9756ae958635b41c23c2813ced))
* **bank-sync:** categorise travel-agency merchants as travel, not rent and utilities ([#1237](https://github.com/lifekit-hq/finance-sentry/issues/1237)) ([62bd37c](https://github.com/lifekit-hq/finance-sentry/commit/62bd37cb76d2098fc3b92b2d9d1c2eb5c58e163c))
* **bank-sync:** converge live MCC rows 4214/4215/4225/5832 to the code mapping ([#1162](https://github.com/lifekit-hq/finance-sentry/issues/1162)) ([fee5781](https://github.com/lifekit-hq/finance-sentry/commit/fee5781cad969df5056fb8604e607fc3167a4b8d))
* **bank-sync:** make the ledger insight line follow the selected period and account ([#1256](https://github.com/lifekit-hq/finance-sentry/issues/1256)) ([7d35069](https://github.com/lifekit-hq/finance-sentry/commit/7d35069ff6dc184e10e83c7cb737a6a26285e625))
* **bank-sync:** reconcile pending rows by date and add repair for retired ones ([#1242](https://github.com/lifekit-hq/finance-sentry/issues/1242)) ([66ed2a8](https://github.com/lifekit-hq/finance-sentry/commit/66ed2a837a9ade39ad3ff77ad166d6f6c1829890))
* **bank-sync:** treat Ukrainian card transfers as non-merchants in subscription detection ([#1179](https://github.com/lifekit-hq/finance-sentry/issues/1179)) ([3e7d917](https://github.com/lifekit-hq/finance-sentry/commit/3e7d917386c2a433fd9cea453d42dc155b9d26c5))
* **e2e:** disambiguate the live smoke's period locator ([#1208](https://github.com/lifekit-hq/finance-sentry/issues/1208)) ([#1209](https://github.com/lifekit-hq/finance-sentry/issues/1209)) ([083882d](https://github.com/lifekit-hq/finance-sentry/commit/083882dc6df1c5fb0cb1c5d36b3b3aa4b4bbe410))
* **e2e:** match the live smoke's Spent/Income tiles as links ([#1213](https://github.com/lifekit-hq/finance-sentry/issues/1213)) ([#1214](https://github.com/lifekit-hq/finance-sentry/issues/1214)) ([8a69f84](https://github.com/lifekit-hq/finance-sentry/commit/8a69f849a60d6f523ed0f8f435ac31244fb7d368))
* **events:** drop the fired card's duplicate second title ([#1232](https://github.com/lifekit-hq/finance-sentry/issues/1232)) ([d905434](https://github.com/lifekit-hq/finance-sentry/commit/d9054342f8fa42b39496098ab132313c9759ef6b))
* **frontend:** compose the asset dossier skeleton from cmn-skeleton presets ([#1233](https://github.com/lifekit-hq/finance-sentry/issues/1233)) ([b368ce8](https://github.com/lifekit-hq/finance-sentry/commit/b368ce82975d7ac93d2ff3b2fc95313c24bc498f))
* **frontend:** make the list the only scroll container on list pages ([#1243](https://github.com/lifekit-hq/finance-sentry/issues/1243)) ([01b55c0](https://github.com/lifekit-hq/finance-sentry/commit/01b55c082111a45ba8f91e3ade85d3e41e6cbef8))
* **frontend:** pin brotli-libs to the CVE-2026-111497 fix in the prod image ([#1260](https://github.com/lifekit-hq/finance-sentry/issues/1260)) ([53a5b9a](https://github.com/lifekit-hq/finance-sentry/commit/53a5b9a1da8a638ce3b75b263bf1cafe339d4bb0))
* **gateway:** drop dead gateway duties and give auth session reads their own API limit ([#1177](https://github.com/lifekit-hq/finance-sentry/issues/1177)) ([f555c2d](https://github.com/lifekit-hq/finance-sentry/commit/f555c2d092201ac088996687028063af11fc59a8))
* **mcp:** carry no bare aggregate unrealized P&L when the cost basis is partial ([#1211](https://github.com/lifekit-hq/finance-sentry/issues/1211)) ([ef910c8](https://github.com/lifekit-hq/finance-sentry/commit/ef910c882f440bca2fbe80068fb6ef19acbd1856)), closes [#982](https://github.com/lifekit-hq/finance-sentry/issues/982)


### Refactoring

* **config:** bind provider configuration through validated Options ([#1181](https://github.com/lifekit-hq/finance-sentry/issues/1181)) ([8a40274](https://github.com/lifekit-hq/finance-sentry/commit/8a4027408e9de2aea8e389f6b63732878a6fbd3d))
* **config:** bind remaining raw configuration reads through validated Options ([#1185](https://github.com/lifekit-hq/finance-sentry/issues/1185)) ([6ea928e](https://github.com/lifekit-hq/finance-sentry/commit/6ea928e079d74a2108ad4711d49f577d57d85ba3))
* **frontend:** bring the Watchlist page up to the shared design system ([#1223](https://github.com/lifekit-hq/finance-sentry/issues/1223)) ([adc9fa9](https://github.com/lifekit-hq/finance-sentry/commit/adc9fa9fe808d609cab5f75f476ed275517f4cb6))
* **frontend:** move remaining stores onto withAsyncStatus and retire global Nullable/AsyncStatus ([#1182](https://github.com/lifekit-hq/finance-sentry/issues/1182)) ([cd166ef](https://github.com/lifekit-hq/finance-sentry/commit/cd166ef222025b9c3f75601b1964f8e1bc7d9b1e))
* **frontend:** replace raw navigation buttons with router links for no-raw-controls ([#1197](https://github.com/lifekit-hq/finance-sentry/issues/1197)) ([5cc8f45](https://github.com/lifekit-hq/finance-sentry/commit/5cc8f4563661f67720083490e6cc3c75e9185784)), closes [#1196](https://github.com/lifekit-hq/finance-sentry/issues/1196)
* **observability:** drop the API's own Loki and file log sinks ([#1183](https://github.com/lifekit-hq/finance-sentry/issues/1183)) ([c82a4a9](https://github.com/lifekit-hq/finance-sentry/commit/c82a4a9d02b9a7bc8ee9964aba572aa3be4b1be7)), closes [#938](https://github.com/lifekit-hq/finance-sentry/issues/938)
* **ui:** use the clickable list row for holding, breakdown and session rows ([#1216](https://github.com/lifekit-hq/finance-sentry/issues/1216)) ([14c05b9](https://github.com/lifekit-hq/finance-sentry/commit/14c05b97cb401a5762db9b6858b6cef1077a2e08))


### Documentation

* **ledger:** route OpenClaw build asks through Kit's relay instead of GitHub issues ([#1170](https://github.com/lifekit-hq/finance-sentry/issues/1170)) ([ba3e670](https://github.com/lifekit-hq/finance-sentry/commit/ba3e670c49d6de963afb5dd3490c37190a286a15))

## [1.16.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.15.0...v1.16.0) (2026-10-19)


### Features

* **agent:** Ledger persona to committed verdicts and direct vault writes ([#1150](https://github.com/lifekit-hq/finance-sentry/issues/1150)) ([25a648d](https://github.com/lifekit-hq/finance-sentry/commit/25a648d3a85aef020477fe0439b410355939a757))
* **auth:** create a Member on first Logto sign-in with the app role ([#1142](https://github.com/lifekit-hq/finance-sentry/issues/1142)) ([e1f2fb5](https://github.com/lifekit-hq/finance-sentry/commit/e1f2fb58f0a2a554739bf7eaddbbc1ad7a5e85dd))
* **auth:** store asset-visibility settings on the profile ([#1145](https://github.com/lifekit-hq/finance-sentry/issues/1145)) ([7c39fa7](https://github.com/lifekit-hq/finance-sentry/commit/7c39fa74d44232e38462d3641f01f6c3044df501))
* **bank-sync:** closed accounts section and card lifecycle notes on Accounts ([#1141](https://github.com/lifekit-hq/finance-sentry/issues/1141)) ([efcc135](https://github.com/lifekit-hq/finance-sentry/commit/efcc1350aeba0f170dd20ab54dccd079305cd393))
* **bank-sync:** one Accounts row for every category, status on the avatar, brokers open in place ([#1138](https://github.com/lifekit-hq/finance-sentry/issues/1138)) ([2e80369](https://github.com/lifekit-hq/finance-sentry/commit/2e80369885906f6cae1e7b892d356f8869143e4f))
* **bank-sync:** retire, reopen and exclude vanished accounts from live totals (card lifecycle 2/3) ([#1135](https://github.com/lifekit-hq/finance-sentry/issues/1135)) ([0c83f1d](https://github.com/lifekit-hq/finance-sentry/commit/0c83f1d7358bb62efed97564dd316d55a5070c11))
* **bank-sync:** show the replaced card line on an in-place card reissue ([#1143](https://github.com/lifekit-hq/finance-sentry/issues/1143)) ([111ac26](https://github.com/lifekit-hq/finance-sentry/commit/111ac2682a26abdf79b9101155fcd3e2af360354))
* **bank-sync:** store IBAN, PANs and card expiry and log would-retire accounts (card lifecycle 1/3) ([#1133](https://github.com/lifekit-hq/finance-sentry/issues/1133)) ([ff50a66](https://github.com/lifekit-hq/finance-sentry/commit/ff50a666b7dfbe6d0861195c6edc36f4427308e1))
* **banksync:** map every MCC in code and fix recategorization side issues ([#1151](https://github.com/lifekit-hq/finance-sentry/issues/1151)) ([9909022](https://github.com/lifekit-hq/finance-sentry/commit/99090222547bbccc466d5dd460cebf336d3a21c3))
* **connections:** probe suspect and Dormant connections and slow Dormant sync cadence ([#1124](https://github.com/lifekit-hq/finance-sentry/issues/1124)) ([6276236](https://github.com/lifekit-hq/finance-sentry/commit/62762369fe7b5fa2ac0e32af4c8352c638e18c20))
* **connections:** surface connection health to users (retrying, reconnect needed, dormant) ([#1128](https://github.com/lifekit-hq/finance-sentry/issues/1128)) ([f55c141](https://github.com/lifekit-hq/finance-sentry/commit/f55c1415bee5ae98d2d2b6aa4d1c391626c74e46))
* **core:** M8 risk statistics to empyrical definitions ([#1156](https://github.com/lifekit-hq/finance-sentry/issues/1156)) ([9b2cf47](https://github.com/lifekit-hq/finance-sentry/commit/9b2cf471020e909f30ea07f59caf1725207ebff8))
* **core:** SourceEvent contract with UTC timestamp, network, fee and status ([#1153](https://github.com/lifekit-hq/finance-sentry/issues/1153)) ([e827ba6](https://github.com/lifekit-hq/finance-sentry/commit/e827ba61a3829ac459829d4ccfc778b2e2776d4f))
* **crypto-sync:** ingest venue fiat and Revolut X transfer flows for crypto contributions vs growth ([#1129](https://github.com/lifekit-hq/finance-sentry/issues/1129)) ([9bf2bb1](https://github.com/lifekit-hq/finance-sentry/commit/9bf2bb196dbc3cd1ef6e5bb7153ce1923f6a7f2b))
* **crypto-sync:** read Binance on-chain legs and match transfers across venues ([#1130](https://github.com/lifekit-hq/finance-sentry/issues/1130)) ([a1c71ec](https://github.com/lifekit-hq/finance-sentry/commit/a1c71ece5b7b4523ac7782385dfa0fc363331bd1))
* **crypto-sync:** read earn, airdrop and dust events into the growth split ([#1131](https://github.com/lifekit-hq/finance-sentry/issues/1131)) ([c48eea6](https://github.com/lifekit-hq/finance-sentry/commit/c48eea68b6c7adfddd57007ec43fc5834e42ab07))
* **crypto:** keep the Binance trade commission and book it as a fee ([#1155](https://github.com/lifekit-hq/finance-sentry/issues/1155)) ([e53742c](https://github.com/lifekit-hq/finance-sentry/commit/e53742c7d12cf425bf6aee6bad11dfede8a39c0d))
* **frontend:** asset-visibility settings and collapsed hidden rows on Accounts ([#1148](https://github.com/lifekit-hq/finance-sentry/issues/1148)) ([6aaa98d](https://github.com/lifekit-hq/finance-sentry/commit/6aaa98dae6cabd6b43075504b3c0dcb84c1dc589))
* **frontend:** continuous paging, shaped skeletons and kept content on revisit ([#1125](https://github.com/lifekit-hq/finance-sentry/issues/1125)) ([bd8efd6](https://github.com/lifekit-hq/finance-sentry/commit/bd8efd61851229efaa06146eafe92ca20c6418be))
* **frontend:** disable phone zoom and open dialogs as bottom sheets on [@lifekit-hq](https://github.com/lifekit-hq) 3.7.0 ([#1140](https://github.com/lifekit-hq/finance-sentry/issues/1140)) ([d919b82](https://github.com/lifekit-hq/finance-sentry/commit/d919b82c0467038ebbf2c66df56128d0b2235e88))
* **frontend:** specific empty states with a way out, and a fixed ledger summary ([#1139](https://github.com/lifekit-hq/finance-sentry/issues/1139)) ([b45eb0e](https://github.com/lifekit-hq/finance-sentry/commit/b45eb0ed3a40677c752ddc7bfe7b06352d2af171))
* **frontend:** sticky Accounts section headers, 44px menu targets and remembered disclosure ([#1121](https://github.com/lifekit-hq/finance-sentry/issues/1121)) ([59eac2c](https://github.com/lifekit-hq/finance-sentry/commit/59eac2c306982b8229993ad4679b06591a2f6122))
* **investments:** hide empty and small positions behind a collapsed row per asset class ([#1149](https://github.com/lifekit-hq/finance-sentry/issues/1149)) ([4de08d3](https://github.com/lifekit-hq/finance-sentry/commit/4de08d3bc69e2bfcaf03e82ea3aea17afa49af3b))
* **research:** Ledger scoreboard - an arena of one ([#986](https://github.com/lifekit-hq/finance-sentry/issues/986)) ([#1152](https://github.com/lifekit-hq/finance-sentry/issues/1152)) ([050da56](https://github.com/lifekit-hq/finance-sentry/commit/050da5636462d9bda49e35e45c5daefebaa9b7b5))
* **research:** one-word scorecard verdict with drill-down on dossier and recommendation card ([#1120](https://github.com/lifekit-hq/finance-sentry/issues/1120)) ([5299fe7](https://github.com/lifekit-hq/finance-sentry/commit/5299fe7baa4d306d10e8bf71b4c170cb4307e2ba))
* **wealth:** annotate hidden rows in the wealth summary with a visibility rule ([#1147](https://github.com/lifekit-hq/finance-sentry/issues/1147)) ([c721986](https://github.com/lifekit-hq/finance-sentry/commit/c72198690466ddd457c0d41261629c33cdac0828))
* **wealth:** brokerage contributions vs growth and time-weighted Book vs SPY ([#1123](https://github.com/lifekit-hq/finance-sentry/issues/1123)) ([3867f96](https://github.com/lifekit-hq/finance-sentry/commit/3867f96b401fb4ffede028232ced92ab8e9af8f6))
* **wealth:** enter Steam and other values by hand as L3 in-economy holdings ([#1154](https://github.com/lifekit-hq/finance-sentry/issues/1154)) ([fdc952a](https://github.com/lifekit-hq/finance-sentry/commit/fdc952af633a890fb4d94319721f50285ee543d1))
* **wealth:** R7 presentation patterns - contributions vs growth, timing gap, growth of 10,000 ([#1157](https://github.com/lifekit-hq/finance-sentry/issues/1157)) ([17d3ef0](https://github.com/lifekit-hq/finance-sentry/commit/17d3ef0dcc80e2a06354ac138c9124ace8213512))


### Bug Fixes

* **bank-sync:** show every negative on Accounts with a minus sign instead of "Owes" ([#1134](https://github.com/lifekit-hq/finance-sentry/issues/1134)) ([0a4e398](https://github.com/lifekit-hq/finance-sentry/commit/0a4e398d84e0f3ba22ee70cb0838c5c1e2411409))
* **brokerage-sync:** keep brokerage link day across IBKR credential relink ([#1127](https://github.com/lifekit-hq/finance-sentry/issues/1127)) ([f507db1](https://github.com/lifekit-hq/finance-sentry/commit/f507db139e2f367cb7d3857b307dd87aea5d0fd5))
* **crypto-sync:** fetch chain details and match transfers for Revolut X external_crypto sends ([#1137](https://github.com/lifekit-hq/finance-sentry/issues/1137)) ([c3e1b96](https://github.com/lifekit-hq/finance-sentry/commit/c3e1b9628a3ddca885c37ead27fb3297f49eb78f))
* **crypto-sync:** read Binance numeric positionId and wrap unreadable success bodies as BinanceException ([#1136](https://github.com/lifekit-hq/finance-sentry/issues/1136)) ([73a3cf6](https://github.com/lifekit-hq/finance-sentry/commit/73a3cf6f075f5894463d0b5d1a6699d8572b55cc))
* **frontend:** pin libexpat to the CVE-2026-77214 fix in the prod image ([#1146](https://github.com/lifekit-hq/finance-sentry/issues/1146)) ([fec2c10](https://github.com/lifekit-hq/finance-sentry/commit/fec2c1045ae37268b9d31e93803a92fcdb54e780))
* **frontend:** restore route view transitions and drop crossfade stopgaps ([#1144](https://github.com/lifekit-hq/finance-sentry/issues/1144)) ([8bcb005](https://github.com/lifekit-hq/finance-sentry/commit/8bcb005f155128883b000aa2147551d6901e99ae))
* **frontend:** static placeholders and history Retry after a failed dashboard range change ([#1126](https://github.com/lifekit-hq/finance-sentry/issues/1126)) ([47b5b29](https://github.com/lifekit-hq/finance-sentry/commit/47b5b297cdcbb51fd3ffca4208f880e196faebf2))
* **wealth:** stop a closed Monobank sub-account failing its institution; show negative net-worth categories ([#1132](https://github.com/lifekit-hq/finance-sentry/issues/1132)) ([1097eee](https://github.com/lifekit-hq/finance-sentry/commit/1097eee9fc2b7ce3672eb7cca730547a7e34efa0))

## [1.15.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.14.0...v1.15.0) (2026-10-15)


### Features

* **859:** provision the VAPID keypair and subject in docker/.env.sops ([#975](https://github.com/lifekit-hq/finance-sentry/issues/975)) ([c2b0dae](https://github.com/lifekit-hq/finance-sentry/commit/c2b0daea993aa9a34500debaa883d99ee0cadebf))
* **agent:** cap Ledger replies with a 75-word Answer shape ([#1116](https://github.com/lifekit-hq/finance-sentry/issues/1116)) ([f82f41c](https://github.com/lifekit-hq/finance-sentry/commit/f82f41c2ee38dafe58d60a49f1797a884ae35560))
* **alerts:** analyst rating-change alert per held name per day ([#927](https://github.com/lifekit-hq/finance-sentry/issues/927)) ([61f9e53](https://github.com/lifekit-hq/finance-sentry/commit/61f9e53e5d27551d8ceb33aa8753887375652262))
* **alerts:** open the server-resolved appPath of each alert ([#917](https://github.com/lifekit-hq/finance-sentry/issues/917)) ([cbd893c](https://github.com/lifekit-hq/finance-sentry/commit/cbd893c6fad6cf05989dbec8e20338c718685b51))
* **alerts:** page, route and render every alert type on the alerts page ([#858](https://github.com/lifekit-hq/finance-sentry/issues/858)) ([900adc1](https://github.com/lifekit-hq/finance-sentry/commit/900adc1a36dc7fddf7bfe2c42e672ab24ecd672f))
* **alerts:** reshape the weekly, FIRE and family briefs into linked terse bullets ([#925](https://github.com/lifekit-hq/finance-sentry/issues/925)) ([63e3068](https://github.com/lifekit-hq/finance-sentry/commit/63e3068b8c5045488afec998129c123073a10990))
* **alerts:** resolve every alert to the app page it is about and open it from push ([#466](https://github.com/lifekit-hq/finance-sentry/issues/466)) ([#912](https://github.com/lifekit-hq/finance-sentry/issues/912)) ([e87629e](https://github.com/lifekit-hq/finance-sentry/commit/e87629e10446892e8e3315154982c9b4889579da))
* **assets:** draw the dossier radar trend with the library line chart ([#919](https://github.com/lifekit-hq/finance-sentry/issues/919)) ([4634b1f](https://github.com/lifekit-hq/finance-sentry/commit/4634b1f3569e537f7f23b77b2475dc5e3e1baccb))
* **assets:** redesign asset dossier with hero, section chips and richer position data ([#1073](https://github.com/lifekit-hq/finance-sentry/issues/1073)) ([f5fd04c](https://github.com/lifekit-hq/finance-sentry/commit/f5fd04cdf9ddf353fec580a9851a31e23f858e7b))
* **assets:** show price and day change in the dossier header ([#965](https://github.com/lifekit-hq/finance-sentry/issues/965)) ([51cd864](https://github.com/lifekit-hq/finance-sentry/commit/51cd8642a5335b020c7109e94d4ece9d1bfca2ef))
* **auth:** close your own account with a 30-day reopenable grace before purge ([#1086](https://github.com/lifekit-hq/finance-sentry/issues/1086)) ([b2743b2](https://github.com/lifekit-hq/finance-sentry/commit/b2743b2082de51f134c0dbec456d0a2194f12b13))
* **auth:** end the Logto session on sign-out (RP-initiated logout) ([#980](https://github.com/lifekit-hq/finance-sentry/issues/980)) ([47a17aa](https://github.com/lifekit-hq/finance-sentry/commit/47a17aac799c82857fcbaf6224e2fba5de541010))
* **auth:** gate sign-in behind Logto only and retire direct Google and password login ([#970](https://github.com/lifekit-hq/finance-sentry/issues/970)) ([76cbcda](https://github.com/lifekit-hq/finance-sentry/commit/76cbcda02cfdb9f271603c19f2330da41e788920))
* **auth:** migrate to the lifekit app-shell standard with per-user synced appearance ([#1074](https://github.com/lifekit-hq/finance-sentry/issues/1074)) ([f5d9d91](https://github.com/lifekit-hq/finance-sentry/commit/f5d9d9153d5e672d82ec3269685a840d98709552))
* **auth:** turn off direct Google sign-in by default in production ([#847](https://github.com/lifekit-hq/finance-sentry/issues/847)) ([0bc4692](https://github.com/lifekit-hq/finance-sentry/commit/0bc4692e8ccf918d3ea3ee38d64f40d4b509295c))
* **bank-sync:** add quick period chips to the transaction ledger ([#922](https://github.com/lifekit-hq/finance-sentry/issues/922)) ([fe07ee1](https://github.com/lifekit-hq/finance-sentry/commit/fe07ee1084a0dd598ca30ca85749356ecb1ed4ba))
* **bank-sync:** apply dashboard period selector to every tile ([#868](https://github.com/lifekit-hq/finance-sentry/issues/868)) ([4fea186](https://github.com/lifekit-hq/finance-sentry/commit/4fea1862a2ded97c227094b6095bc4879b74b728))
* **bank-sync:** brokerage and exchange nav rows on Accounts open Investments by provider ([#1114](https://github.com/lifekit-hq/finance-sentry/issues/1114)) ([c0985d4](https://github.com/lifekit-hq/finance-sentry/commit/c0985d4b1a3e099b8101e62cf9472fdd16a0f10f))
* **bank-sync:** carry dashboard range into transaction drill-downs ([#870](https://github.com/lifekit-hq/finance-sentry/issues/870)) ([a04a3a6](https://github.com/lifekit-hq/finance-sentry/commit/a04a3a6604dcfb455e0da7117c2124a93cac3f14))
* **bank-sync:** connection health core and policy in shadow mode (Option B S1) ([#891](https://github.com/lifekit-hq/finance-sentry/issues/891)) ([07b35e6](https://github.com/lifekit-hq/finance-sentry/commit/07b35e6c3bd8b3858acb5b945c6e76e3fd04fcae))
* **bank-sync:** drill flow breakdown figures down to their transactions ([#914](https://github.com/lifekit-hq/finance-sentry/issues/914)) ([0fdc428](https://github.com/lifekit-hq/finance-sentry/commit/0fdc42882ab9a757de68e82616a13a1eb3697a19))
* **bank-sync:** filter bar on the global transaction ledger with URL sync ([#884](https://github.com/lifekit-hq/finance-sentry/issues/884)) ([01d092d](https://github.com/lifekit-hq/finance-sentry/commit/01d092d3a73aa7bc270d460fb073603d6664d94d))
* **bank-sync:** ledger filter sheet for period, type and category ([#972](https://github.com/lifekit-hq/finance-sentry/issues/972)) ([3d9276b](https://github.com/lifekit-hq/finance-sentry/commit/3d9276b8b28450a9677119ede590f2f01ce13690))
* **bank-sync:** link transaction drawer, net worth and budget category to ledger views ([#911](https://github.com/lifekit-hq/finance-sentry/issues/911)) ([7cdbba6](https://github.com/lifekit-hq/finance-sentry/commit/7cdbba6663166bc5058fdacf235a4062460f70c5))
* **bank-sync:** route Monobank and TrueLayer sync failures through the connection-health policy (S2) ([#1082](https://github.com/lifekit-hq/finance-sentry/issues/1082)) ([a41cac0](https://github.com/lifekit-hq/finance-sentry/commit/a41cac09b6108df1249ccbada3a40b6a24601781))
* **bank-sync:** switch dashboard period presets to 1W/MTD/1M/3M/YTD/1Y/ALL ([#890](https://github.com/lifekit-hq/finance-sentry/issues/890)) ([32f29e1](https://github.com/lifekit-hq/finance-sentry/commit/32f29e1fd6c29d6a751c99aa3cb5017d4612cc59))
* **bank-sync:** value-first position rows, reconnect attention row and subtotal headers on Accounts ([#1111](https://github.com/lifekit-hq/finance-sentry/issues/1111)) ([7aad176](https://github.com/lifekit-hq/finance-sentry/commit/7aad176c8d695a6568cc02e10c244616921a956d))
* **brokerage-sync:** name Deposits & Withdrawals and Change in NAV in the IBKR Flex guide ([#1092](https://github.com/lifekit-hq/finance-sentry/issues/1092)) ([2382660](https://github.com/lifekit-hq/finance-sentry/commit/238266070c324dcb0be1a1087dcca2bf2c96a53b))
* **brokerage-sync:** simplify Interactive Brokers connect to a two-field Flex form ([#852](https://github.com/lifekit-hq/finance-sentry/issues/852)) ([f20dec8](https://github.com/lifekit-hq/finance-sentry/commit/f20dec818377e066fdfe18e5163aafd34fd050d5))
* **brokerage:** connect Inzhur by pasting the refresh-token session ([#987](https://github.com/lifekit-hq/finance-sentry/issues/987)) ([a0f005e](https://github.com/lifekit-hq/finance-sentry/commit/a0f005ed1cdeebf034077101b220ba98997160db))
* **brokerage:** publish IBKR Flex positions and cash as holdings ([#849](https://github.com/lifekit-hq/finance-sentry/issues/849)) ([95262dd](https://github.com/lifekit-hq/finance-sentry/commit/95262ddabfdda16e85ba3132d110ed43f2cf061c))
* **brokerage:** sync the owner's Inzhur cabinet, read-only, once a day ([#920](https://github.com/lifekit-hq/finance-sentry/issues/920)) ([cc2e556](https://github.com/lifekit-hq/finance-sentry/commit/cc2e5569a4a79d5ebf567aab9ecea2ff3c2dcfef))
* **budgets:** show month-end pace on budget summary, budgets page and get_budget_status ([#874](https://github.com/lifekit-hq/finance-sentry/issues/874)) ([a878dd6](https://github.com/lifekit-hq/finance-sentry/commit/a878dd66b59f71bdea8a3059c82a33b1a6935406))
* **companion:** carry an absolute appUrl on the agent wake and MCP companion event ([#916](https://github.com/lifekit-hq/finance-sentry/issues/916)) ([18bf926](https://github.com/lifekit-hq/finance-sentry/commit/18bf926be3a79d2a0a2f14543250c23953799770))
* **companion:** push subscription storage and API ([#861](https://github.com/lifekit-hq/finance-sentry/issues/861)) ([bbf54d5](https://github.com/lifekit-hq/finance-sentry/commit/bbf54d5f51267152bc3294e15813549f649203a3))
* **companion:** push the deduped analyst rating-change alert to phone ([#988](https://github.com/lifekit-hq/finance-sentry/issues/988)) ([eb915f0](https://github.com/lifekit-hq/finance-sentry/commit/eb915f0eb8a0b8eff6fa16d1b420ee31f1b5acc7))
* **companion:** save problem reports and forward them to the fleet inbox ([#1001](https://github.com/lifekit-hq/finance-sentry/issues/1001)) ([0b98fb5](https://github.com/lifekit-hq/finance-sentry/commit/0b98fb536bb49d97a9a779e93ec7c4725accf4a0))
* **companion:** send Web Push notifications via CompanionPushJob ([#862](https://github.com/lifekit-hq/finance-sentry/issues/862)) ([22afdc1](https://github.com/lifekit-hq/finance-sentry/commit/22afdc1c43e1948ac530287ae04639ce467714b3))
* **companion:** wire realtime agent push via gateway hook ([#643](https://github.com/lifekit-hq/finance-sentry/issues/643)) ([#899](https://github.com/lifekit-hq/finance-sentry/issues/899)) ([90783a4](https://github.com/lifekit-hq/finance-sentry/commit/90783a450dbe4842b90622b272b0bf6da89f25c0))
* **connections:** add RateLimited and NotReady failure classes with NotBefore ([#1101](https://github.com/lifekit-hq/finance-sentry/issues/1101)) ([0617623](https://github.com/lifekit-hq/finance-sentry/commit/0617623f6bf8143d4211df12983f44c014a51ab0))
* **connections:** drive IBKR sync-failure alerts from the connection-health policy; Flex, Binance and Revolut X classified in shadow ([#1083](https://github.com/lifekit-hq/finance-sentry/issues/1083)) ([58430a5](https://github.com/lifekit-hq/finance-sentry/commit/58430a571004be7fe1d39d5cd6fc9122bd0a08c2))
* **connections:** early re-checks for once-a-day Flex failures and a failures-and-retries contract ([#1103](https://github.com/lifekit-hq/finance-sentry/issues/1103)) ([ea5e9bb](https://github.com/lifekit-hq/finance-sentry/commit/ea5e9bbe074d626a0fa91579b69009bb1a372748))
* **core:** add the pure measure engine (M1-M6, M9) with golden fixtures ([#1098](https://github.com/lifekit-hq/finance-sentry/issues/1098)) ([0c419dc](https://github.com/lifekit-hq/finance-sentry/commit/0c419dce5403b23b4515818e351aac5143cf70a6))
* **core:** add typed Headline record and carry it on headline figures and MCP tools ([#1104](https://github.com/lifekit-hq/finance-sentry/issues/1104)) ([ba9f445](https://github.com/lifekit-hq/finance-sentry/commit/ba9f4458d884e5cbd102784f31b82b6fbcbb2f4f))
* **dashboard:** re-stack net-worth chart as cash and invested, add invested change ([#995](https://github.com/lifekit-hq/finance-sentry/issues/995)) ([75e8a40](https://github.com/lifekit-hq/finance-sentry/commit/75e8a40356b50efef6b5e78cca639cc213c6051f))
* **dashboard:** show invested and cash under the net-worth hero ([#992](https://github.com/lifekit-hq/finance-sentry/issues/992)) ([c3e099a](https://github.com/lifekit-hq/finance-sentry/commit/c3e099af2635c1e422830840cdaafa7eabcc58c9))
* **events:** open the entity each events-page entry is about ([#918](https://github.com/lifekit-hq/finance-sentry/issues/918)) ([eebc9a2](https://github.com/lifekit-hq/finance-sentry/commit/eebc9a217a79840297d9aad26496bb4e65cb24c0))
* **frontend:** add Report a problem sheet and clickable version footer ([#1051](https://github.com/lifekit-hq/finance-sentry/issues/1051)) ([83d3c88](https://github.com/lifekit-hq/finance-sentry/commit/83d3c88e31d66b53b99832b394ae46a2642f382f))
* **frontend:** adopt lifekit Monogram favicon, PWA icons and self-hosted Inter ([#856](https://github.com/lifekit-hq/finance-sentry/issues/856)) ([953f870](https://github.com/lifekit-hq/finance-sentry/commit/953f870ac9b24dccbded00d4b78ba0ee5456ed8a))
* **frontend:** adopt lifekit-common filter bar, chip row and sticky list sections ([#1115](https://github.com/lifekit-hq/finance-sentry/issues/1115)) ([ec0e633](https://github.com/lifekit-hq/finance-sentry/commit/ec0e633245842f72549a055c79aea3d09b35b43e))
* **frontend:** adopt the lifekit theme engine with a Settings &gt; Appearance colour picker ([#971](https://github.com/lifekit-hq/finance-sentry/issues/971)) ([5eb9363](https://github.com/lifekit-hq/finance-sentry/commit/5eb936372fe4ff0ae3462937c890d6b3e4783764))
* **frontend:** adopt the phone contract for page chrome, More page and avatar ([#962](https://github.com/lifekit-hq/finance-sentry/issues/962)) ([13f8e41](https://github.com/lifekit-hq/finance-sentry/commit/13f8e41e8c73c2b9b4b2636ab67b2a0fc134fad7))
* **frontend:** back ledger search with ?q= and drill into it from alerts, flow breakdown and subscriptions ([#924](https://github.com/lifekit-hq/finance-sentry/issues/924)) ([b6dcb35](https://github.com/lifekit-hq/finance-sentry/commit/b6dcb35ea2b61feac3cbfaa401ae18f49b54e0ca))
* **frontend:** bump [@lifekit-hq](https://github.com/lifekit-hq) packages to ^1.1.0 ([#879](https://github.com/lifekit-hq/finance-sentry/issues/879)) ([1bec087](https://github.com/lifekit-hq/finance-sentry/commit/1bec087fbd319d52975907518e4f5585781ecd5d))
* **frontend:** click through from dashboard and holdings charts to their entity pages ([#1012](https://github.com/lifekit-hq/finance-sentry/issues/1012)) ([7c6ae49](https://github.com/lifekit-hq/finance-sentry/commit/7c6ae49a556f18b783a608cb3d43ea6b2044adef))
* **frontend:** fixed colours for asset classes, gain/loss and money in/out ([#981](https://github.com/lifekit-hq/finance-sentry/issues/981)) ([1a7ffa2](https://github.com/lifekit-hq/finance-sentry/commit/1a7ffa24c44cc0bca67aea3bc5bd8ded43a221a8))
* **frontend:** link investment holdings and analyst actions to their targets ([#913](https://github.com/lifekit-hq/finance-sentry/issues/913)) ([9dca01e](https://github.com/lifekit-hq/finance-sentry/commit/9dca01e11597a7f77618e1f546356fd4c415a144))
* **frontend:** one dashboard hero card with scrubbable net-worth chart ([#966](https://github.com/lifekit-hq/finance-sentry/issues/966)) ([6df5706](https://github.com/lifekit-hq/finance-sentry/commit/6df57060b7804c2ed9d188415bfb37875360bd23))
* **frontend:** quality badges and reason sheet on headline figures ([#1107](https://github.com/lifekit-hq/finance-sentry/issues/1107)) ([0646fa8](https://github.com/lifekit-hq/finance-sentry/commit/0646fa8b5571d96f8e60eddb4a100ab6d87fbfc3))
* **frontend:** set page titles through Route.title and a TitleStrategy ([#954](https://github.com/lifekit-hq/finance-sentry/issues/954)) ([#1008](https://github.com/lifekit-hq/finance-sentry/issues/1008)) ([0690674](https://github.com/lifekit-hq/finance-sentry/commit/069067498b3044d8b89d85ea84eff1c7ed9be308))
* **frontend:** upgrade @lifekit-hq/* to v1.2.0 ([#887](https://github.com/lifekit-hq/finance-sentry/issues/887)) ([0622bec](https://github.com/lifekit-hq/finance-sentry/commit/0622becfd739ed145f2ddc23afd69af657eff7f5))
* **frontend:** what's new panel from the CHANGELOG and plain notes ([#998](https://github.com/lifekit-hq/finance-sentry/issues/998)) ([b390e6c](https://github.com/lifekit-hq/finance-sentry/commit/b390e6c7d7d76f930787a8771ece5b27f5bf24d2))
* **holdings:** provider filter and ?provider= deep link on Investments ([#1110](https://github.com/lifekit-hq/finance-sentry/issues/1110)) ([739468d](https://github.com/lifekit-hq/finance-sentry/commit/739468db92e238aeacd48788c906696c5cfe484e))
* **holdings:** show each holding's day change from the research quote ([#964](https://github.com/lifekit-hq/finance-sentry/issues/964)) ([e0f5b75](https://github.com/lifekit-hq/finance-sentry/commit/e0f5b751eea32c4e57d7fc2e1b1965abe4b98e47))
* **mcp:** serve the finance framework primer as an MCP resource ([#1118](https://github.com/lifekit-hq/finance-sentry/issues/1118)) ([dbd3d00](https://github.com/lifekit-hq/finance-sentry/commit/dbd3d0039b509c5235fe1a5cf97e7b81a8a90edd))
* **observability:** export per-job consecutive-failure streak metric ([#1031](https://github.com/lifekit-hq/finance-sentry/issues/1031)) ([c0f4ffc](https://github.com/lifekit-hq/finance-sentry/commit/c0f4ffc38297d00cd88e71b59a734f82549efaef))
* **radar:** holdings-based return beside the book vs SPY value change ([#1100](https://github.com/lifekit-hq/finance-sentry/issues/1100)) ([ce894d5](https://github.com/lifekit-hq/finance-sentry/commit/ce894d564a81a880e04656ab674b62994d8afa3f))
* **research:** add watchlist page ([#1112](https://github.com/lifekit-hq/finance-sentry/issues/1112)) ([3433349](https://github.com/lifekit-hq/finance-sentry/commit/343334966fc23cf8356107c3fb8db6345afc4eb0))
* **research:** asset dossier stage 2 - chart, checks and return decomposition ([#1075](https://github.com/lifekit-hq/finance-sentry/issues/1075)) ([5cc8108](https://github.com/lifekit-hq/finance-sentry/commit/5cc8108ee0f8303d07fedd30b71a74bcb15c99a2))
* **research:** Ledger proposes Add/Trim/Exit/Hold recommendations for owner confirmation ([#1077](https://github.com/lifekit-hq/finance-sentry/issues/1077)) ([e35b1db](https://github.com/lifekit-hq/finance-sentry/commit/e35b1db90a827976411898be1440ffcd4731640c))
* **research:** read ifrs-full 20-F/40-F fundamentals for foreign private issuers ([#837](https://github.com/lifekit-hq/finance-sentry/issues/837)) ([#896](https://github.com/lifekit-hq/finance-sentry/issues/896)) ([fb94e09](https://github.com/lifekit-hq/finance-sentry/commit/fb94e097325091c5628801815e054e93dedc2525))
* **research:** reconcile macro calendar dates and fire macro event alerts once ([#1113](https://github.com/lifekit-hq/finance-sentry/issues/1113)) ([e90d737](https://github.com/lifekit-hq/finance-sentry/commit/e90d737dd2d8bc95690cca970bdb3b3c8a6edc3d))
* **research:** score annual-only filers on fiscal-year periods ([#907](https://github.com/lifekit-hq/finance-sentry/issues/907)) ([b64db96](https://github.com/lifekit-hq/finance-sentry/commit/b64db96ec0d449042b57a39b03825a9c9ebe5283))
* **research:** source-agnostic fundamentals provider chain with provenance ([#910](https://github.com/lifekit-hq/finance-sentry/issues/910)) ([32e6b25](https://github.com/lifekit-hq/finance-sentry/commit/32e6b25bcb6478e1dcc9c02e3e206509b70a4d6c))
* **settings:** add push notification settings (spec 859 step 5) ([#867](https://github.com/lifekit-hq/finance-sentry/issues/867)) ([79d3207](https://github.com/lifekit-hq/finance-sentry/commit/79d32078f29c5be559db8f22947d36d4b2ace41a))
* **shell:** list held names, watchlist names and accounts in the command palette ([#923](https://github.com/lifekit-hq/finance-sentry/issues/923)) ([ecc27d4](https://github.com/lifekit-hq/finance-sentry/commit/ecc27d45a7d629d80c79927f0530904606e38b28))
* **subscriptions:** track commitments from a picked transaction with one Add dialog ([#848](https://github.com/lifekit-hq/finance-sentry/issues/848)) ([8c1f083](https://github.com/lifekit-hq/finance-sentry/commit/8c1f08357bc9e393fbedeffa76851e2b48e10a2d))
* **wealth:** add FIRE date tile to the dashboard and FIRE assumption controls in settings ([#882](https://github.com/lifekit-hq/finance-sentry/issues/882)) ([642caf9](https://github.com/lifekit-hq/finance-sentry/commit/642caf9aecfd5024f9fb86a2a2ec00a83e6f9be4))
* **wealth:** convert net-worth history rows at each date's published rate ([#1105](https://github.com/lifekit-hq/finance-sentry/issues/1105)) ([95f12f7](https://github.com/lifekit-hq/finance-sentry/commit/95f12f78f8fe31a36797017021ca89510e7eb276))
* **wealth:** freeze legacy sleeve columns and count other sources in net worth ([#1109](https://github.com/lifekit-hq/finance-sentry/issues/1109)) ([ed6f639](https://github.com/lifekit-hq/finance-sentry/commit/ed6f6391320bcba5d4b317752f8704e8fc232efd))
* **wealth:** hide net-worth change percentage across a scope change ([#1097](https://github.com/lifekit-hq/finance-sentry/issues/1097)) ([dc454c7](https://github.com/lifekit-hq/finance-sentry/commit/dc454c7ebb205091e47ec4c1d38c2979378acac0))
* **wealth:** read net-worth history, FIRE and dashboard from per-source snapshot rows ([#1108](https://github.com/lifekit-hq/finance-sentry/issues/1108)) ([2d307c8](https://github.com/lifekit-hq/finance-sentry/commit/2d307c813955437e516e0859191cbb0edca2a35c))
* **wealth:** send a monthly FIRE brief alert with the gauge and its assumptions ([#885](https://github.com/lifekit-hq/finance-sentry/issues/885)) ([9b05fe7](https://github.com/lifekit-hq/finance-sentry/commit/9b05fe7925b00d2acfbaed6b0ad90063a900fca8))
* **wealth:** split net-worth snapshots into cash and invested per sleeve ([#994](https://github.com/lifekit-hq/finance-sentry/issues/994)) ([915063a](https://github.com/lifekit-hq/finance-sentry/commit/915063aa6efd35f41ab583dc67b65ac9e73239d7))
* **wealth:** type FX conversion status and surface FX_TODAY_RATE / FX_UNKNOWN_1TO1 on headline figures ([#1099](https://github.com/lifekit-hq/finance-sentry/issues/1099)) ([91dc762](https://github.com/lifekit-hq/finance-sentry/commit/91dc762edc7139306bb43b434a17a7d48cb3f0b8))
* **wealth:** write one net_worth_snapshot_sources row per wealth source ([#1106](https://github.com/lifekit-hq/finance-sentry/issues/1106)) ([0802ddc](https://github.com/lifekit-hq/finance-sentry/commit/0802ddc59fb2d3e8031f4a3ebd01ac5d71eb35f9))


### Bug Fixes

* **agent:** give chat widget and sessions panel overlay semantics ([#1027](https://github.com/lifekit-hq/finance-sentry/issues/1027)) ([87507e9](https://github.com/lifekit-hq/finance-sentry/commit/87507e9ffc70b47e74cbcedb6291423085d3e3ba))
* **agent:** hide the floating Ledger chat button on phone widths ([#854](https://github.com/lifekit-hq/finance-sentry/issues/854)) ([6f5d9a6](https://github.com/lifekit-hq/finance-sentry/commit/6f5d9a6e3c6ed93235457d7c881f1f78f1694c2d))
* **agent:** note Code Mode camelCase callables in the OpenClaw adapter ([#1117](https://github.com/lifekit-hq/finance-sentry/issues/1117)) ([584f34c](https://github.com/lifekit-hq/finance-sentry/commit/584f34cb74b9e0dd8c948e92b96c5cccc3809079))
* **agent:** stream chat over HttpClient so the auth interceptor refreshes it ([#984](https://github.com/lifekit-hq/finance-sentry/issues/984)) ([b66fe78](https://github.com/lifekit-hq/finance-sentry/commit/b66fe78bc0849daa796907a1e9352813f9d3bc32))
* **assets:** map the radar severities the API emits on the asset dossier ([#1071](https://github.com/lifekit-hq/finance-sentry/issues/1071)) ([50a7ddb](https://github.com/lifekit-hq/finance-sentry/commit/50a7ddb4502b39fb03021c6bae7f1407fde5a191))
* **assets:** render dossier position, valuation and trend with library primitives ([#878](https://github.com/lifekit-hq/finance-sentry/issues/878)) ([450d7f4](https://github.com/lifekit-hq/finance-sentry/commit/450d7f4f2e603db398b469baaa40b3d7598627f4))
* **auth:** persist the Data Protection key ring in the Auth database ([#977](https://github.com/lifekit-hq/finance-sentry/issues/977)) ([e342690](https://github.com/lifekit-hq/finance-sentry/commit/e3426902a4c561795b5999b6cab01e1e4096a247))
* **auth:** validate FIRE assumption bounds on PUT /profile ([#894](https://github.com/lifekit-hq/finance-sentry/issues/894)) ([76f2f58](https://github.com/lifekit-hq/finance-sentry/commit/76f2f589839745cf2469423e9873d02dcfd20176))
* **bank-sync:** bind transaction from/to date filters as UTC so the ledger query stops 500ing ([#1022](https://github.com/lifekit-hq/finance-sentry/issues/1022)) ([cc9aefc](https://github.com/lifekit-hq/finance-sentry/commit/cc9aefcd96d51cdcf18129b51ba173c0d132f014))
* **bank-sync:** categorize incoming MCC 4829 transfers as TRANSFER_IN ([#1087](https://github.com/lifekit-hq/finance-sentry/issues/1087)) ([d690a7c](https://github.com/lifekit-hq/finance-sentry/commit/d690a7c04d33342b19e33468c73750b20d0c3e83))
* **bank-sync:** claim the account atomically before a sync ([#983](https://github.com/lifekit-hq/finance-sentry/issues/983)) ([ec8f496](https://github.com/lifekit-hq/finance-sentry/commit/ec8f496e04921119ce9ac8563b584690a6a02ea0))
* **bank-sync:** classify sync failures by type and tailor alert copy ([#877](https://github.com/lifekit-hq/finance-sentry/issues/877)) ([f73a34b](https://github.com/lifekit-hq/finance-sentry/commit/f73a34be8f2a7e0ebe336faf3f66c5d03c4e9fa0))
* **bank-sync:** open every Top spendings category in the ledger with its transactions ([#889](https://github.com/lifekit-hq/finance-sentry/issues/889)) ([bde6a94](https://github.com/lifekit-hq/finance-sentry/commit/bde6a946992d0a9a18a985740321149b0e0d4d57))
* **bank-sync:** open transactions with the account preselected from an accounts row ([#909](https://github.com/lifekit-hq/finance-sentry/issues/909)) ([3eb577f](https://github.com/lifekit-hq/finance-sentry/commit/3eb577fdc1305e7780a92696fb6974b77fe6624b))
* **bank-sync:** poll sync status via @lifekit-hq/core poll() so it stops on unsubscribe ([#985](https://github.com/lifekit-hq/finance-sentry/issues/985)) ([73ce1cd](https://github.com/lifekit-hq/finance-sentry/commit/73ce1cdd64d5c1b8961ce7b6a32389dc6af2851c))
* **bank-sync:** remove sync jobs of inactive accounts; let Hangfire retry Inzhur reads ([#1004](https://github.com/lifekit-hq/finance-sentry/issues/1004)) ([a0ab5ed](https://github.com/lifekit-hq/finance-sentry/commit/a0ab5ed0bf1397f1b396128f3ce8b15ffd453056)), closes [#941](https://github.com/lifekit-hq/finance-sentry/issues/941)
* **bank-sync:** report reauth_required and expired connections in get_sync_health; sync housekeeping ([#875](https://github.com/lifekit-hq/finance-sentry/issues/875)) ([279edb4](https://github.com/lifekit-hq/finance-sentry/commit/279edb44a6cbd0b191a1433f802336adfe203907))
* **bank-sync:** resolve the replaced TrueLayer connection's reconnect alert after a successful reconnect ([#1084](https://github.com/lifekit-hq/finance-sentry/issues/1084)) ([8afba15](https://github.com/lifekit-hq/finance-sentry/commit/8afba15dcafd466e17671f087ada4e6171c45232))
* **bank-sync:** restore the pre-884 transactions filters and account chips ([#906](https://github.com/lifekit-hq/finance-sentry/issues/906)) ([38ecd54](https://github.com/lifekit-hq/finance-sentry/commit/38ecd54815a32c062077afc11d9c92aaef2c5b98))
* **brokerage-sync:** end the daily IBKR Flex window yesterday and stop hiding 1003 ([#1093](https://github.com/lifekit-hq/finance-sentry/issues/1093)) ([6fb2246](https://github.com/lifekit-hq/finance-sentry/commit/6fb2246557624088a9c39a01d91edc309971d523))
* **brokerage-sync:** keep the Inzhur session alive hourly, apart from the daily read ([#1067](https://github.com/lifekit-hq/finance-sentry/issues/1067)) ([9e17da0](https://github.com/lifekit-hq/finance-sentry/commit/9e17da0b3de57c413d82d4f52599a438a78b1989))
* **brokerage:** correct Inzhur kopeck amounts and backfill its ledger history ([#1065](https://github.com/lifekit-hq/finance-sentry/issues/1065)) ([28d74f8](https://github.com/lifekit-hq/finance-sentry/commit/28d74f897dffda59d83c18a6eb22af65c675ed05))
* **brokerage:** show Inzhur holdings in their own currency (UAH) ([#1044](https://github.com/lifekit-hq/finance-sentry/issues/1044)) ([c3e1e0f](https://github.com/lifekit-hq/finance-sentry/commit/c3e1e0f34fcd0ddd47fc0df2ee57ea54b4867935))
* **companion:** never relay a resolved SyncFailure ([#876](https://github.com/lifekit-hq/finance-sentry/issues/876)) ([58bb38a](https://github.com/lifekit-hq/finance-sentry/commit/58bb38acb04b99b5f731302aeda924c0023ee369))
* **companion:** use the real gateway hook token for the realtime push ([#643](https://github.com/lifekit-hq/finance-sentry/issues/643)) ([#904](https://github.com/lifekit-hq/finance-sentry/issues/904)) ([b859a1a](https://github.com/lifekit-hq/finance-sentry/commit/b859a1acdc6dc714d5d97ca7d62fbbcc4333ebe7))
* **connections:** pause scheduled syncs on ActionRequired connections, probing daily ([#1096](https://github.com/lifekit-hq/finance-sentry/issues/1096)) ([271c1ed](https://github.com/lifekit-hq/finance-sentry/commit/271c1ed8b1a165360aa03f0bcba2a608cc59bbfb))
* **deploy:** rename prod compose project to finance-sentry, keeping the docker_* volumes ([#989](https://github.com/lifekit-hq/finance-sentry/issues/989)) ([1bdcabf](https://github.com/lifekit-hq/finance-sentry/commit/1bdcabfa3bc09266270dbbcd57573ea6adfa98eb))
* **deploy:** wait out the gateway's reactivation and keep the live smoke to one sign-in ([#990](https://github.com/lifekit-hq/finance-sentry/issues/990)) ([b598bbd](https://github.com/lifekit-hq/finance-sentry/commit/b598bbd6141d0b41f25c4597ad543ab4b34fa421))
* **frontend:** AA contrast for settings avatar and resolved alerts; no empty chart while loading ([#1032](https://github.com/lifekit-hq/finance-sentry/issues/1032)) ([351baf2](https://github.com/lifekit-hq/finance-sentry/commit/351baf2fee2a0072dc1987b794d52a9e687eb328))
* **frontend:** consume shared theme bootstrap and ThemeService from lifekit-common ([#888](https://github.com/lifekit-hq/finance-sentry/issues/888)) ([5b16c9e](https://github.com/lifekit-hq/finance-sentry/commit/5b16c9eeb98fd2cd3ca8a5288d45dfe128e50991))
* **frontend:** generate whats-new.json in the compose dev frontend ([#1002](https://github.com/lifekit-hq/finance-sentry/issues/1002)) ([fe3e6f3](https://github.com/lifekit-hq/finance-sentry/commit/fe3e6f3e322080db856bbd715bffa0977594ca97))
* **frontend:** group ledger transactions by viewer-local calendar day ([#845](https://github.com/lifekit-hq/finance-sentry/issues/845)) ([cc4dba6](https://github.com/lifekit-hq/finance-sentry/commit/cc4dba643af86d2fc4f2a9853e5a5f4fc27ba22b))
* **frontend:** honest loading, error and offline states on dashboard, accounts, ledger and login ([#973](https://github.com/lifekit-hq/finance-sentry/issues/973)) ([4a652d3](https://github.com/lifekit-hq/finance-sentry/commit/4a652d34f4e24bec109e101492fd635848021fce))
* **frontend:** keep last content above mobile tab bar, fix alerts filter and subscriptions sort ([#1089](https://github.com/lifekit-hq/finance-sentry/issues/1089)) ([cdcbba7](https://github.com/lifekit-hq/finance-sentry/commit/cdcbba7cd770eb3943a5b968bae607739aa60325))
* **frontend:** keep the dashboard hero a constant height across ranges and loading ([#979](https://github.com/lifekit-hq/finance-sentry/issues/979)) ([4ed2f81](https://github.com/lifekit-hq/finance-sentry/commit/4ed2f81344abc6550ea0a0039fc3016056464b65))
* **frontend:** let the service worker fetch the logo hosts img-src admits ([#921](https://github.com/lifekit-hq/finance-sentry/issues/921)) ([98426cd](https://github.com/lifekit-hq/finance-sentry/commit/98426cd501663622724578921936f427e6a86690))
* **frontend:** match mobile keyboards to the field with inputmode, enterkeyhint and autocomplete ([#893](https://github.com/lifekit-hq/finance-sentry/issues/893)) ([e3490c0](https://github.com/lifekit-hq/finance-sentry/commit/e3490c0be9d159149bbf9a9b77a5fd769316d86e))
* **frontend:** neutral non-status UI accents and identity-keyed category colours ([#1046](https://github.com/lifekit-hq/finance-sentry/issues/1046)) ([8367e26](https://github.com/lifekit-hq/finance-sentry/commit/8367e26f618e2388586b60303b13a6a9c0e38d31))
* **frontend:** render remaining loading, error and empty states through cmn-async-state ([#1025](https://github.com/lifekit-hq/finance-sentry/issues/1025)) ([275f612](https://github.com/lifekit-hq/finance-sentry/commit/275f6127544f876ffde0bcc927a8106351ea1d6c))
* **frontend:** replace role=button rows with native buttons stretched over the row ([#1009](https://github.com/lifekit-hq/finance-sentry/issues/1009)) ([9acd07d](https://github.com/lifekit-hq/finance-sentry/commit/9acd07dd14e1c4f9aa4213df3d13a2c4b6ae366e))
* **frontend:** run unit tests headless by default ([#883](https://github.com/lifekit-hq/finance-sentry/issues/883)) ([11e40a9](https://github.com/lifekit-hq/finance-sentry/commit/11e40a973db5b50475e8ade46d1cff5371a90dc4))
* **frontend:** serve precompressed assets and gate cold-load LCP ([#881](https://github.com/lifekit-hq/finance-sentry/issues/881)) ([19c123f](https://github.com/lifekit-hq/finance-sentry/commit/19c123ff82e7a1104a0e61dd4a8f2ac1af6c5eb1))
* **frontend:** show dashboard totals in the profile base currency instead of hard-coded USD ([#895](https://github.com/lifekit-hq/finance-sentry/issues/895)) ([47e5674](https://github.com/lifekit-hq/finance-sentry/commit/47e56747362d33cdf39b4a3f18c15adc9b63f8e7))
* **frontend:** take the Playwright webServer port from E2E_PORT so concurrent local e2e runs don't collide ([#1068](https://github.com/lifekit-hq/finance-sentry/issues/1068)) ([981ad26](https://github.com/lifekit-hq/finance-sentry/commit/981ad26711bdf115b49bbb3c343575ac9cfe7a58))
* **frontend:** use the shared lifekit relative-time formatter ([#915](https://github.com/lifekit-hq/finance-sentry/issues/915)) ([b595575](https://github.com/lifekit-hq/finance-sentry/commit/b595575aea0e0445f12e131fb17869858c1c21af))
* **gateway:** readable 429 and separate session-bootstrap rate limit ([#1088](https://github.com/lifekit-hq/finance-sentry/issues/1088)) ([7fe5552](https://github.com/lifekit-hq/finance-sentry/commit/7fe5552d53f7a10d395cd59891bf7527e7e547be))
* **holdings:** count broker cash as Cash, not Equities, and keep it out of the palette ([#974](https://github.com/lifekit-hq/finance-sentry/issues/974)) ([cdabbfa](https://github.com/lifekit-hq/finance-sentry/commit/cdabbfa609f4dc98044163daa678a9b6737a69f2))
* **pwa:** align browser chrome with the lifekit standard and gate it in CI ([#928](https://github.com/lifekit-hq/finance-sentry/issues/928)) ([a207d43](https://github.com/lifekit-hq/finance-sentry/commit/a207d434b126fe0f1a495723ed94042b09eac7ce))
* **radar:** measure book return vs SPY on invested brokerage, cash excluded ([#996](https://github.com/lifekit-hq/finance-sentry/issues/996)) ([8ecb013](https://github.com/lifekit-hq/finance-sentry/commit/8ecb0133a3fbc2984998f25b8c53e33243475649))
* **research:** filter the asset dossier's next earnings to earnings events ([#1072](https://github.com/lifekit-hq/finance-sentry/issues/1072)) ([e6a36f4](https://github.com/lifekit-hq/finance-sentry/commit/e6a36f437fa88d049d2921e66b6acee5eb4a6ef8))
* **research:** map jsonb list columns as EF collections and filter tickers/theses in SQL ([#1018](https://github.com/lifekit-hq/finance-sentry/issues/1018)) ([a4b035d](https://github.com/lifekit-hq/finance-sentry/commit/a4b035d44bb333d0c4892bd386bafb2d0adc3f35))
* **research:** parse TrendForce dates as UTC regardless of host zone ([#880](https://github.com/lifekit-hq/finance-sentry/issues/880)) ([39066c8](https://github.com/lifekit-hq/finance-sentry/commit/39066c8558ce3ace1b293f200c1c1e479f29a0d1))
* **research:** read asset dossier sections sequentially so sections stop vanishing ([#1070](https://github.com/lifekit-hq/finance-sentry/issues/1070)) ([28c972a](https://github.com/lifekit-hq/finance-sentry/commit/28c972a9a1198d6da2a5023e47b4d23bf72eab64))
* **research:** unique partial index on Active opportunity candidates ([#1066](https://github.com/lifekit-hq/finance-sentry/issues/1066)) ([daf5bdc](https://github.com/lifekit-hq/finance-sentry/commit/daf5bdc4fa0221de75a69dbfb304e0298f8955ed))
* **settings:** remove dead Email and 2FA edits, state the low-balance currency, land on /dashboard ([#1076](https://github.com/lifekit-hq/finance-sentry/issues/1076)) ([a3d0aa1](https://github.com/lifekit-hq/finance-sentry/commit/a3d0aa1eeee8449845a7c15d1cc26dcc8c85c2c2))
* **settings:** validate FIRE assumptions with reactive forms and toast on the server result ([#1021](https://github.com/lifekit-hq/finance-sentry/issues/1021)) ([0fe31be](https://github.com/lifekit-hq/finance-sentry/commit/0fe31be692fb2e8b0a19cdb17dc26ae41acd6160))
* **wealth,mcp:** tag cash in the accounts list, get_account_summary and get_tax_lots ([#997](https://github.com/lifekit-hq/finance-sentry/issues/997)) ([520c60f](https://github.com/lifekit-hq/finance-sentry/commit/520c60f5367652fd0bb8c2eb55d29b5835a6ba2d))
* **wealth:** correct net-worth history inflated by pre-fix Inzhur kopeck values ([#1079](https://github.com/lifekit-hq/finance-sentry/issues/1079)) ([0b46321](https://github.com/lifekit-hq/finance-sentry/commit/0b46321bba647f0a425998ca90ea8bd9c2ca187d))
* **wealth:** restore net-worth rows M005 dipped before the Inzhur inflation began ([#1081](https://github.com/lifekit-hq/finance-sentry/issues/1081)) ([7ead9e0](https://github.com/lifekit-hq/finance-sentry/commit/7ead9e00a8b74cc581b729ddbcc3441bbf98fc09))
* **wealth:** show and open a position's full ticker instead of its four-character cut ([#1095](https://github.com/lifekit-hq/finance-sentry/issues/1095)) ([a62b462](https://github.com/lifekit-hq/finance-sentry/commit/a62b46216a11f17322d32062466413f2fe8b4fa3))
* **wealth:** show the FIRE card in the profile base currency ([#897](https://github.com/lifekit-hq/finance-sentry/issues/897)) ([26f9bf4](https://github.com/lifekit-hq/finance-sentry/commit/26f9bf44bf781ac564d741e5c2860266ce3671ae))


### Performance

* **backend:** replace load-then-loop writes with ExecuteUpdate/ExecuteDelete ([#1005](https://github.com/lifekit-hq/finance-sentry/issues/1005)) ([71a36d3](https://github.com/lifekit-hq/finance-sentry/commit/71a36d32c4a9f2c517fd37365e25df33e976de9d))
* **tooling:** speed up no-mistakes pre-check (NuGet volume, 2-slot lock) ([#903](https://github.com/lifekit-hq/finance-sentry/issues/903)) ([d56fde2](https://github.com/lifekit-hq/finance-sentry/commit/d56fde2b0d90424e24da194ef4601f92985f8778))


### Refactoring

* **agent:** trim Ledger persona under OpenClaw's 20k bootstrap limit ([#968](https://github.com/lifekit-hq/finance-sentry/issues/968)) ([60b35a0](https://github.com/lifekit-hq/finance-sentry/commit/60b35a08c966d1d544d07c7f3b194f30fdc03542))
* **agent:** use the built-in SSE writer and parser ([#946](https://github.com/lifekit-hq/finance-sentry/issues/946)) ([#1020](https://github.com/lifekit-hq/finance-sentry/issues/1020)) ([a76d767](https://github.com/lifekit-hq/finance-sentry/commit/a76d767d224bf9f244e4ec370018b26858cc8be7))
* **alerts:** move alerts store onto withAsyncStatus ([#1064](https://github.com/lifekit-hq/finance-sentry/issues/1064)) ([ea1264c](https://github.com/lifekit-hq/finance-sentry/commit/ea1264cac7890fc9bca3f2e0afff3fe225507e64))
* **api:** handle API errors with IExceptionHandler instead of the BankSync middleware ([#932](https://github.com/lifekit-hq/finance-sentry/issues/932)) ([#1013](https://github.com/lifekit-hq/finance-sentry/issues/1013)) ([7d020c8](https://github.com/lifekit-hq/finance-sentry/commit/7d020c84da6f9b0f0d8c0e4fe59c76072ba68e2a))
* **assets:** move dossier store onto withNamedAsyncStatus ([#1059](https://github.com/lifekit-hq/finance-sentry/issues/1059)) ([22fb95c](https://github.com/lifekit-hq/finance-sentry/commit/22fb95c748c182f412289517b2b9793ecb46cdd3))
* **auth:** apply persistence conventions and shared design-time factory to AuthDbContext ([#947](https://github.com/lifekit-hq/finance-sentry/issues/947)) ([#1047](https://github.com/lifekit-hq/finance-sentry/issues/1047)) ([1e9be28](https://github.com/lifekit-hq/finance-sentry/commit/1e9be2838dfa028abec35772e705d6dbc1c326a1))
* **auth:** bind Jwt through validated JwtOptions and share one token validation setup with the MCP host (part of [#940](https://github.com/lifekit-hq/finance-sentry/issues/940)) ([#1016](https://github.com/lifekit-hq/finance-sentry/issues/1016)) ([b2d9632](https://github.com/lifekit-hq/finance-sentry/commit/b2d9632866e325bad23146486dfc9cb467d55aa8))
* **auth:** mark auth requests with HttpContext tokens and share one in-flight refresh ([#957](https://github.com/lifekit-hq/finance-sentry/issues/957)) ([#1011](https://github.com/lifekit-hq/finance-sentry/issues/1011)) ([3bfae93](https://github.com/lifekit-hq/finance-sentry/commit/3bfae93695b9603d40760867dd232f97ce625c01))
* **auth:** remove user-facing password endpoints, keep break-glass login flag ([#1014](https://github.com/lifekit-hq/finance-sentry/issues/1014)) ([c6c428f](https://github.com/lifekit-hq/finance-sentry/commit/c6c428f8625c0c9337e14cf4a4e93ea8a1872e4d))
* **backend:** convert Budgets, Events, Subscriptions, Risk and Retention contexts to OwnerScopedDbContext ([#1038](https://github.com/lifekit-hq/finance-sentry/issues/1038)) ([db68875](https://github.com/lifekit-hq/finance-sentry/commit/db6887546e09b30c61b3c6771a693c21ca897f02))
* **backend:** scope Agent, Alerts, Analytics, BankSync, BrokerageSync and CryptoSync DbContexts through OwnerScopedDbContext ([#1041](https://github.com/lifekit-hq/finance-sentry/issues/1041)) ([fe1bde3](https://github.com/lifekit-hq/finance-sentry/commit/fe1bde368e979e907b7652cfc6ffe648efee8a0f))
* **backend:** scope Companion, Radar and Research contexts through shared owner-scoped base ([#1045](https://github.com/lifekit-hq/finance-sentry/issues/1045)) ([e170820](https://github.com/lifekit-hq/finance-sentry/commit/e170820a30b661cc4dbe4b600f17937a2d92787f))
* **backend:** stamp UpdatedAt with a SaveChangesInterceptor ([#1007](https://github.com/lifekit-hq/finance-sentry/issues/1007)) ([586b0b5](https://github.com/lifekit-hq/finance-sentry/commit/586b0b5bea5bb4663006efa1df58617a073a0a57))
* **backend:** upsert Wealth, Events and Subscriptions rows with INSERT ... ON CONFLICT ([#1042](https://github.com/lifekit-hq/finance-sentry/issues/1042)) ([760f695](https://github.com/lifekit-hq/finance-sentry/commit/760f695f2be964e332490d927084c98334128ad3))
* **bank-sync:** drop the unused audit_logs table and its retention policy ([#1055](https://github.com/lifekit-hq/finance-sentry/issues/1055)) ([c2226a7](https://github.com/lifekit-hq/finance-sentry/commit/c2226a79a2c54b95101f202fd0cf21f4f1244bbc))
* **bank-sync:** move FIRE store onto withAsyncStatus ([#1054](https://github.com/lifekit-hq/finance-sentry/issues/1054)) ([0d25dbc](https://github.com/lifekit-hq/finance-sentry/commit/0d25dbc82d7045c2cf7331b2cfd8a52dfac6d605))
* **bank-sync:** move flow-breakdown store onto withAsyncStatus ([#1058](https://github.com/lifekit-hq/finance-sentry/issues/1058)) ([2135d7c](https://github.com/lifekit-hq/finance-sentry/commit/2135d7cc082aece197277282f52c96cfedd3d679))
* **bank-sync:** move transaction-ledger store onto withAsyncStatus ([#1063](https://github.com/lifekit-hq/finance-sentry/issues/1063)) ([8ae4237](https://github.com/lifekit-hq/finance-sentry/commit/8ae4237c4f5acb7ac9f28ef5b1618ca879441877))
* **bank-sync:** named IsActive query filter on BankAccount ([#943](https://github.com/lifekit-hq/finance-sentry/issues/943)) ([#1006](https://github.com/lifekit-hq/finance-sentry/issues/1006)) ([adbfccc](https://github.com/lifekit-hq/finance-sentry/commit/adbfcccaa33e3176d1e7d63a903ce2866371a784))
* **bank-sync:** pin a committed merchant with INSERT ... ON CONFLICT ([#1037](https://github.com/lifekit-hq/finance-sentry/issues/1037)) ([3a60f8f](https://github.com/lifekit-hq/finance-sentry/commit/3a60f8f258837d582b39a2c09a23a836f27862c0))
* **bank-sync:** sync dashboard and flow-breakdown query params through withUrlSync (part of [#955](https://github.com/lifekit-hq/finance-sentry/issues/955)) ([#1024](https://github.com/lifekit-hq/finance-sentry/issues/1024)) ([3c75205](https://github.com/lifekit-hq/finance-sentry/commit/3c75205af89f20f380d9ab6362b51aa8f36f780f))
* **bank-sync:** sync transaction ledger query params through withUrlSync (closes [#955](https://github.com/lifekit-hq/finance-sentry/issues/955)) ([#1026](https://github.com/lifekit-hq/finance-sentry/issues/1026)) ([2c623f0](https://github.com/lifekit-hq/finance-sentry/commit/2c623f06875a999afa2b2e6c12d268ec3641a32d))
* **budgets:** move budgets store onto withAsyncStatus ([#1062](https://github.com/lifekit-hq/finance-sentry/issues/1062)) ([94528d8](https://github.com/lifekit-hq/finance-sentry/commit/94528d84d643ea038d1fa9381f74e36bab6681c8))
* **caches:** bound provider caches with a size limit and drive expiry from TimeProvider ([#1023](https://github.com/lifekit-hq/finance-sentry/issues/1023)) ([cf91308](https://github.com/lifekit-hq/finance-sentry/commit/cf91308ce7425a142089722863a6880004f413c8))
* **companion:** upsert events, settings, push subscriptions and watermarks with INSERT ... ON CONFLICT ([#936](https://github.com/lifekit-hq/finance-sentry/issues/936)) ([#1040](https://github.com/lifekit-hq/finance-sentry/issues/1040)) ([1bd6a98](https://github.com/lifekit-hq/finance-sentry/commit/1bd6a9855b26dcec38315cb6bdc8541ecf125d46))
* **crypto-sync:** upsert holdings with INSERT ... ON CONFLICT ([#936](https://github.com/lifekit-hq/finance-sentry/issues/936)) ([#1015](https://github.com/lifekit-hq/finance-sentry/issues/1015)) ([f70c5b9](https://github.com/lifekit-hq/finance-sentry/commit/f70c5b93abfaca5710a3bdbfa6b6a7cafca42db7))
* **events:** move events store onto withNamedAsyncStatus ([#1060](https://github.com/lifekit-hq/finance-sentry/issues/1060)) ([25ea125](https://github.com/lifekit-hq/finance-sentry/commit/25ea125ea7493ee4e42421ed81d44b8adff33ef1))
* **frontend:** adopt cmn-async-state on events and truelayer picker ([#901](https://github.com/lifekit-hq/finance-sentry/issues/901)) ([f12c434](https://github.com/lifekit-hq/finance-sentry/commit/f12c43442e3358c84c7dfc2ed9cf46635463c75f))
* **frontend:** adopt cmn-tab-group for accounts and events tabs ([#892](https://github.com/lifekit-hq/finance-sentry/issues/892)) ([b535426](https://github.com/lifekit-hq/finance-sentry/commit/b535426c6d3914a63f2981cd7cf1b99e09636cb9))
* **frontend:** adopt lifekit-common 1.0.0 app-layout ([#871](https://github.com/lifekit-hq/finance-sentry/issues/871)) ([be41391](https://github.com/lifekit-hq/finance-sentry/commit/be413910d08ae9ecdcdfa9e03e6f195f5e2b1dda))
* **frontend:** consolidate date keys and labels on formatDate with one app locale ([#1029](https://github.com/lifekit-hq/finance-sentry/issues/1029)) ([992752c](https://github.com/lifekit-hq/finance-sentry/commit/992752cb99f42efabd017ae2cde59126f7a3ca14))
* **frontend:** move holdings, dossier, dashboard, flow breakdown, accounts and ledger onto cmn-async-state ([#967](https://github.com/lifekit-hq/finance-sentry/issues/967)) ([d74c744](https://github.com/lifekit-hq/finance-sentry/commit/d74c74444efb8c5bcef036f8b935335ba792cdab))
* **frontend:** take base.css and cmn-page-container from lifekit-common ([#929](https://github.com/lifekit-hq/finance-sentry/issues/929)) ([a2ea709](https://github.com/lifekit-hq/finance-sentry/commit/a2ea709905319e5bfb56c416d570820117d54b80))
* **frontend:** use extractErrorCode from @lifekit-hq/core ([#1003](https://github.com/lifekit-hq/finance-sentry/issues/1003)) ([d39f406](https://github.com/lifekit-hq/finance-sentry/commit/d39f406ed0cab2ed803c856c14c7b4f4746f4510))
* **frontend:** use lk-segmented for single-choice pickers in alerts and subscriptions ([#1010](https://github.com/lifekit-hq/finance-sentry/issues/1010)) ([3c5fecd](https://github.com/lifekit-hq/finance-sentry/commit/3c5fecd57883346f7fa2a4243aa11ea9cf0243b3))
* **holdings:** move holdings store onto withAsyncStatus ([#1053](https://github.com/lifekit-hq/finance-sentry/issues/1053)) ([41e69d4](https://github.com/lifekit-hq/finance-sentry/commit/41e69d48703a965d2d82b4c531dfb96a5c610c06))
* **infrastructure:** add OwnerScopedDbContext base with owner filter and shared column conventions (part of [#947](https://github.com/lifekit-hq/finance-sentry/issues/947)) ([#1019](https://github.com/lifekit-hq/finance-sentry/issues/1019)) ([d2a649b](https://github.com/lifekit-hq/finance-sentry/commit/d2a649b5ab757e5d6ce36cf8347b5ad381e59dae))
* **infrastructure:** adopt Microsoft.Extensions.Http.Resilience for provider HTTP retries and rate limits ([#1017](https://github.com/lifekit-hq/finance-sentry/issues/1017)) ([45db6f5](https://github.com/lifekit-hq/finance-sentry/commit/45db6f50267715cdce0a01daf92c9a89303f2f82))
* **observability:** drop correlation-id layer and TraceEnricher for W3C trace ids ([#1048](https://github.com/lifekit-hq/finance-sentry/issues/1048)) ([50ae616](https://github.com/lifekit-hq/finance-sentry/commit/50ae61616d90f67a117337c8073b10afffc12989))
* **observability:** remove in-app consecutive-failure alerting in favour of the Grafana rule ([#1035](https://github.com/lifekit-hq/finance-sentry/issues/1035)) ([aef852f](https://github.com/lifekit-hq/finance-sentry/commit/aef852fd9a2fa02f7a95148e55516d74fe29b95e))
* **radar:** upsert daily bars and universe members with INSERT ... ON CONFLICT ([#936](https://github.com/lifekit-hq/finance-sentry/issues/936)) ([#1039](https://github.com/lifekit-hq/finance-sentry/issues/1039)) ([d1095bc](https://github.com/lifekit-hq/finance-sentry/commit/d1095bc3144cd596a2710706b44a7c27b74eeada))
* **research:** upsert Research rows with INSERT ... ON CONFLICT ([#1043](https://github.com/lifekit-hq/finance-sentry/issues/1043)) ([8c51247](https://github.com/lifekit-hq/finance-sentry/commit/8c512473716f5effe867a43dc44cff2054414eb4))
* **settings:** move Settings, Push and People stores onto withAsyncStatus ([#1050](https://github.com/lifekit-hq/finance-sentry/issues/1050)) ([5a376e4](https://github.com/lifekit-hq/finance-sentry/commit/5a376e4b76f0db54d7de105780240068609043ff))
* **subscriptions:** move commitment-picker store onto withAsyncStatus ([#1057](https://github.com/lifekit-hq/finance-sentry/issues/1057)) ([9a0fc53](https://github.com/lifekit-hq/finance-sentry/commit/9a0fc5338a1cbda4e0532f6102de119fb6a4a0b2))
* **subscriptions:** move subscriptions store onto named withAsyncStatus slices ([#1061](https://github.com/lifekit-hq/finance-sentry/issues/1061)) ([ccf4067](https://github.com/lifekit-hq/finance-sentry/commit/ccf40677f83fcfbc6d480686c707cf752f4e6382))
* **wealth:** wrap banking, brokerage and crypto readers as IWealthSource registrations ([#1102](https://github.com/lifekit-hq/finance-sentry/issues/1102)) ([6aa02b1](https://github.com/lifekit-hq/finance-sentry/commit/6aa02b1e358b1425dc54a953b5ee7dd54c28102b))
* **whats-new:** move whats-new store onto withAsyncStatus ([#1056](https://github.com/lifekit-hq/finance-sentry/issues/1056)) ([f27715a](https://github.com/lifekit-hq/finance-sentry/commit/f27715aa15ad318d4cf9ae2b858b94ac4a3a0c99))


### Documentation

* **040:** fold live-only OpenClaw Ledger persona changes back ([#416](https://github.com/lifekit-hq/finance-sentry/issues/416)) ([#900](https://github.com/lifekit-hq/finance-sentry/issues/900)) ([5a3999e](https://github.com/lifekit-hq/finance-sentry/commit/5a3999eef65956f505b3f522921f2efd4c873230))
* **040:** fold post-[#900](https://github.com/lifekit-hq/finance-sentry/issues/900) live Ledger persona changes back ([#416](https://github.com/lifekit-hq/finance-sentry/issues/416)) ([#1078](https://github.com/lifekit-hq/finance-sentry/issues/1078)) ([b3a9e2a](https://github.com/lifekit-hq/finance-sentry/commit/b3a9e2a903d53deb28f37e4ae9617b115ccdc265))
* **040:** mark Ledger persona agent-as-code deploy as done ([#1080](https://github.com/lifekit-hq/finance-sentry/issues/1080)) ([f6e7bfb](https://github.com/lifekit-hq/finance-sentry/commit/f6e7bfb1b3ee56b0238813ec599e855754954a34))
* **726:** record the owner's 2026-10-07 answers, close OQ-1..OQ-10 ([#963](https://github.com/lifekit-hq/finance-sentry/issues/963)) ([0478508](https://github.com/lifekit-hq/finance-sentry/commit/047850886681e2efb93b6f1269406916bdae84a1))
* **859:** spec Web Push notifications, amending 031 FR-015/SC-007 ([#860](https://github.com/lifekit-hq/finance-sentry/issues/860)) ([6fdb929](https://github.com/lifekit-hq/finance-sentry/commit/6fdb9293584c29513384a89a2336d1fd829578b9))
* **agents:** add Platform first section ([#855](https://github.com/lifekit-hq/finance-sentry/issues/855)) ([837479c](https://github.com/lifekit-hq/finance-sentry/commit/837479c5f977beaa5fc8b3f8de193d6d65e1c716))
* **agents:** apply the backpass trial - app-state refresh moves to the periodic pass, drop stale sections, gate runs touched e2e specs, corrections-only document note ([#978](https://github.com/lifekit-hq/finance-sentry/issues/978)) ([5dbc740](https://github.com/lifekit-hq/finance-sentry/commit/5dbc740041c74f9682ede468167d0c121bbda479))
* **agents:** merge CLAUDE.md into AGENTS.md as the single instruction file ([#850](https://github.com/lifekit-hq/finance-sentry/issues/850)) ([2a365d6](https://github.com/lifekit-hq/finance-sentry/commit/2a365d64dddcbbe6170a2ddc38579d771b9703c1))
* **finance:** relabel Book vs SPY as change in invested value; add finance framework doc ([#1094](https://github.com/lifekit-hq/finance-sentry/issues/1094)) ([8de2323](https://github.com/lifekit-hq/finance-sentry/commit/8de2323229fc2dc1b64aa48712300ed198144659))
* **spec:** add 726 portfolio construction spec and plan ([#902](https://github.com/lifekit-hq/finance-sentry/issues/902)) ([fb4533e](https://github.com/lifekit-hq/finance-sentry/commit/fb4533e4850d68583536a639d6d34d986b080a14)), closes [#726](https://github.com/lifekit-hq/finance-sentry/issues/726)

## [1.14.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.13.0...v1.14.0) (2026-10-05)


### Features

* **agent:** restrict agent chat and Ledger write-ups to the Owner role ([#757](https://github.com/lifekit-hq/finance-sentry/issues/757)) ([f36e0c9](https://github.com/lifekit-hq/finance-sentry/commit/f36e0c9d7aa6d255b63e0eefc54b9970582228a3))
* **alerts:** scope alerts to the current user with a named Owner query filter ([#773](https://github.com/lifekit-hq/finance-sentry/issues/773)) ([34edf43](https://github.com/lifekit-hq/finance-sentry/commit/34edf43888c228274a7c16853834c7a4213e40fa))
* **api:** attach rate-limit policies and require hostname/edge config ([#834](https://github.com/lifekit-hq/finance-sentry/issues/834)) ([e927c64](https://github.com/lifekit-hq/finance-sentry/commit/e927c646986ee15f3a6747535e6902ece08ef9dd))
* **auth:** add Owner/Member roles with permission claims and frontend guards ([#770](https://github.com/lifekit-hq/finance-sentry/issues/770)) ([90d47e1](https://github.com/lifekit-hq/finance-sentry/commit/90d47e19e8ec1a4cb9ab7708231e148b7dbf18e0))
* **auth:** invite-only onboarding with an owner People page ([#776](https://github.com/lifekit-hq/finance-sentry/issues/776)) ([b83c762](https://github.com/lifekit-hq/finance-sentry/commit/b83c762b57dcfc4aae1b98947b85722ec9e09c60))
* **auth:** move the API host to the stock ASP.NET Core authentication pipeline ([#755](https://github.com/lifekit-hq/finance-sentry/issues/755)) ([774419a](https://github.com/lifekit-hq/finance-sentry/commit/774419aacbf74432d176c34bc3b41c3110e11d01))
* **auth:** scope refresh tokens and MCP authorization codes to the current user with the Owner query filter ([#781](https://github.com/lifekit-hq/finance-sentry/issues/781)) ([046f44b](https://github.com/lifekit-hq/finance-sentry/commit/046f44bd07bc6b3d5c94a94f539de7efe61e90cb))
* **auth:** seed a dedicated smoke account for the post-deploy live smoke ([#835](https://github.com/lifekit-hq/finance-sentry/issues/835)) ([423a654](https://github.com/lifekit-hq/finance-sentry/commit/423a6540b9f6582c347bf9f06f99814dcc0ef549))
* **auth:** sign in through the lifekit OIDC provider ([#828](https://github.com/lifekit-hq/finance-sentry/issues/828)) ([f9a8ba8](https://github.com/lifekit-hq/finance-sentry/commit/f9a8ba8f7e9a3a09ab77924b7eae1afbf757c5d9))
* **backend:** scope Agent, Analytics, Budgets, Companion, Events, Risk and Wealth with the Owner query filter ([#779](https://github.com/lifekit-hq/finance-sentry/issues/779)) ([264a928](https://github.com/lifekit-hq/finance-sentry/commit/264a928daef2a55f771fc5c1a0b6e2c977a551fc))
* **banksync:** scope BankSync, BrokerageSync and CryptoSync to the current user with the Owner query filter ([#775](https://github.com/lifekit-hq/finance-sentry/issues/775)) ([73a5d15](https://github.com/lifekit-hq/finance-sentry/commit/73a5d15e66bd828bedd0e7466a751c0eb0368cc9))
* **deploy:** deploy CI-built images by commit SHA ([#771](https://github.com/lifekit-hq/finance-sentry/issues/771)) ([b0deb80](https://github.com/lifekit-hq/finance-sentry/commit/b0deb8005bf80d5c33a647db7ae8b64d4325bb38))
* **frontend:** adopt [@lifekit-hq](https://github.com/lifekit-hq) 0.5.0 phone shell and table list rows ([#783](https://github.com/lifekit-hq/finance-sentry/issues/783)) ([6fa3d57](https://github.com/lifekit-hq/finance-sentry/commit/6fa3d570b9c7e55fffd390cd40d9eb16677bab2e))
* **frontend:** adopt the shared lifekit-common PWA prompts and update service ([#791](https://github.com/lifekit-hq/finance-sentry/issues/791)) ([2885a9f](https://github.com/lifekit-hq/finance-sentry/commit/2885a9f38c37f6568ebe9406f1f424f0c20bba93))
* **frontend:** day-grouped transactions, tidier holdings and asset dossier ([#787](https://github.com/lifekit-hq/finance-sentry/issues/787)) ([47404a4](https://github.com/lifekit-hq/finance-sentry/commit/47404a4b8cac99b9b50e2b3c42b7c5979011dc16))
* **frontend:** drop the header theme toggle from the app shell ([#821](https://github.com/lifekit-hq/finance-sentry/issues/821)) ([514d5dd](https://github.com/lifekit-hq/finance-sentry/commit/514d5dd33a0964da5e06917cfc0249dfea51b372))
* **frontend:** installable PWA app shell with API-safe service worker ([#778](https://github.com/lifekit-hq/finance-sentry/issues/778)) ([c670e01](https://github.com/lifekit-hq/finance-sentry/commit/c670e01db771468bb3b51497386e928bb2bb386a))
* **frontend:** login copy, Ledger sessions sheet on phone, avatar initial from signed-in user ([#789](https://github.com/lifekit-hq/finance-sentry/issues/789)) ([4e07bda](https://github.com/lifekit-hq/finance-sentry/commit/4e07bda316b705028950b35aab95ebe00dc792aa))
* **frontend:** shared money pipe, responsive stat grids, skeletons and library form controls ([#774](https://github.com/lifekit-hq/finance-sentry/issues/774)) ([0f351c4](https://github.com/lifekit-hq/finance-sentry/commit/0f351c4fc93a210064a6bba1aa1acaaf2612149f))
* **frontend:** simplify Dashboard and Accounts pages ([9eca32b](https://github.com/lifekit-hq/finance-sentry/commit/9eca32ba0f171444fb66fea86a3c8ca5d691a4b1))
* **frontend:** simplify Subscriptions, Budgets, Alerts and Events pages ([#788](https://github.com/lifekit-hq/finance-sentry/issues/788)) ([b6d2286](https://github.com/lifekit-hq/finance-sentry/commit/b6d22869be2cc0e16e801b1f58b2a6251b89a4aa))
* **gateway:** add security headers and a public listener limited to app and API ([#822](https://github.com/lifekit-hq/finance-sentry/issues/822)) ([8f47865](https://github.com/lifekit-hq/finance-sentry/commit/8f47865b678a6072ce907a50e41b0dc217b38bd5))
* **mcp:** move the MCP HTTP host to the stock ASP.NET Core authentication pipeline ([#760](https://github.com/lifekit-hq/finance-sentry/issues/760)) ([92b136c](https://github.com/lifekit-hq/finance-sentry/commit/92b136c4b84949fd15936dcd4483026a605e7014))
* **ops:** run the uptime probe as a compose service instead of operator cron ([#761](https://github.com/lifekit-hq/finance-sentry/issues/761)) ([6a2fc3e](https://github.com/lifekit-hq/finance-sentry/commit/6a2fc3e19096bcc7357919d3d9120c5e67ce88d8))
* **radar,subscriptions:** scope Radar and Subscriptions to the current user with the Owner query filter ([#780](https://github.com/lifekit-hq/finance-sentry/issues/780)) ([d5a3001](https://github.com/lifekit-hq/finance-sentry/commit/d5a30011bcccad0d975ad3c71d1092e0ba32171f))
* **research:** fire scheduled policy review on recorded cadence ([#765](https://github.com/lifekit-hq/finance-sentry/issues/765)) ([b6aa2df](https://github.com/lifekit-hq/finance-sentry/commit/b6aa2df80ea6ca76d63794031ab2a09ed94396e2))
* **research:** prove the look-ahead detectors on real events and report silent ones ([#698](https://github.com/lifekit-hq/finance-sentry/issues/698)) ([#764](https://github.com/lifekit-hq/finance-sentry/issues/764)) ([7668543](https://github.com/lifekit-hq/finance-sentry/commit/766854351b754800d9efa639d2aa3967d60ae5e6))
* **research:** re-measure risk tolerance and enforce drawdown tolerance ([#768](https://github.com/lifekit-hq/finance-sentry/issues/768)) ([e56bf46](https://github.com/lifekit-hq/finance-sentry/commit/e56bf464ba12f84086738e99f51f93d382fa8579))
* **research:** scope Research to the current user with the Owner query filter ([#777](https://github.com/lifekit-hq/finance-sentry/issues/777)) ([cd19dbc](https://github.com/lifekit-hq/finance-sentry/commit/cd19dbc5d633706228fd832fd8276893d1b014f8))
* **research:** surface a benchmark-relative track record ([#766](https://github.com/lifekit-hq/finance-sentry/issues/766)) ([e9f1f15](https://github.com/lifekit-hq/finance-sentry/commit/e9f1f153f226c4087a9441900f9402fcc4b231c7))


### Bug Fixes

* **agent:** move Ledger conversation delete behind a ••• menu ([#801](https://github.com/lifekit-hq/finance-sentry/issues/801)) ([6a86aa9](https://github.com/lifekit-hq/finance-sentry/commit/6a86aa90a4a78320bff9fda40fc08b2331ce2681))
* **alerts:** hide raw SEC URL in filing alerts and open filing in new tab ([#831](https://github.com/lifekit-hq/finance-sentry/issues/831)) ([489bdc8](https://github.com/lifekit-hq/finance-sentry/commit/489bdc8fccf6f41c25d52b37fea7b39f961cbd19))
* **alerts:** make a policy acknowledgement cover every alert derived from that policy ([#762](https://github.com/lifekit-hq/finance-sentry/issues/762)) ([15dbf12](https://github.com/lifekit-hq/finance-sentry/commit/15dbf12a00872790787227578091d370670c78d3))
* **analytics:** allowlist SQL guard functions and revoke set_config from PUBLIC ([#750](https://github.com/lifekit-hq/finance-sentry/issues/750)) ([baabb55](https://github.com/lifekit-hq/finance-sentry/commit/baabb55bc2a162a72ec223506da69abb40afa4f6))
* **api:** flush fatal unhandled exceptions to the log before the process dies ([#748](https://github.com/lifekit-hq/finance-sentry/issues/748)) ([16f3c39](https://github.com/lifekit-hq/finance-sentry/commit/16f3c39e58f4af496b87274d1de6b92aa4791ab9))
* **api:** register recurring jobs in a background service with lock-aware retry ([#746](https://github.com/lifekit-hq/finance-sentry/issues/746)) ([1e9d24b](https://github.com/lifekit-hq/finance-sentry/commit/1e9d24b56f6870f297f8dcb68ff6f33cf3878134))
* **assets:** plain-language labels and rendered markdown in asset dossier ([#799](https://github.com/lifekit-hq/finance-sentry/issues/799)) ([a9c23e7](https://github.com/lifekit-hq/finance-sentry/commit/a9c23e77e3bb49c607824efc179cabfdff71c5e0))
* **assets:** use surface-raised token for dossier rows in dark mode ([#806](https://github.com/lifekit-hq/finance-sentry/issues/806)) ([877fcb2](https://github.com/lifekit-hq/finance-sentry/commit/877fcb2195729be951a095e4f457058898f69f27))
* **auth:** remove no-audience token exception from API host ([#792](https://github.com/lifekit-hq/finance-sentry/issues/792)) ([4a5a64a](https://github.com/lifekit-hq/finance-sentry/commit/4a5a64a15d9684fe261f775cd3cc57e82dede1ab))
* **auth:** require Owner role for Hangfire dashboard and restrict forwarded-header trust ([#751](https://github.com/lifekit-hq/finance-sentry/issues/751)) ([1ca08e7](https://github.com/lifekit-hq/finance-sentry/commit/1ca08e7461ce5a7506584babb4ec9a3ba3cc6a15))
* **auth:** restyle MCP connect page with page header and card ([#811](https://github.com/lifekit-hq/finance-sentry/issues/811)) ([cd41af7](https://github.com/lifekit-hq/finance-sentry/commit/cd41af7d59706ab3a63919812669de0445c4b5cd))
* **auth:** tell a locked-out user the account is locked ([#819](https://github.com/lifekit-hq/finance-sentry/issues/819)) ([b9115ac](https://github.com/lifekit-hq/finance-sentry/commit/b9115acff14749b90d238adbc5b3d24938b3552a))
* **bank-sync:** bind the TrueLayer callback state to the initiating browser ([#752](https://github.com/lifekit-hq/finance-sentry/issues/752)) ([4a5a042](https://github.com/lifekit-hq/finance-sentry/commit/4a5a042ec65da53a881671fc6de80ae07b4aafe9))
* **bank-sync:** calm dashboard Month pace chips ([#793](https://github.com/lifekit-hq/finance-sentry/issues/793)) ([ba5ba03](https://github.com/lifekit-hq/finance-sentry/commit/ba5ba03897ae1969f5da841583149ee1500c813e))
* **bank-sync:** Flow breakdown month stepper, Saved label and category share bars ([#832](https://github.com/lifekit-hq/finance-sentry/issues/832)) ([a3566fe](https://github.com/lifekit-hq/finance-sentry/commit/a3566fef1c7559efdd7b26cf3edd488d075a1321))
* **bank-sync:** mark TrueLayer connection expired when refresh is rejected during discovery ([#785](https://github.com/lifekit-hq/finance-sentry/issues/785)) ([cd4e138](https://github.com/lifekit-hq/finance-sentry/commit/cd4e138bcde59b40bf4b5e14a63df6217a80f692))
* **bank-sync:** phone list rows, 16px gutter and 2x2 stats on Month breakdown ([#796](https://github.com/lifekit-hq/finance-sentry/issues/796)) ([fea0471](https://github.com/lifekit-hq/finance-sentry/commit/fea0471386365cb9401dd45e40d1f79b9163b541))
* **bank-sync:** show sync status as text on phone Accounts list ([#800](https://github.com/lifekit-hq/finance-sentry/issues/800)) ([d1fab3a](https://github.com/lifekit-hq/finance-sentry/commit/d1fab3a8c964b5f121ddd97dd9a30f4175ac8165))
* **bank-sync:** two-row month stat tiles on phone dashboard ([#803](https://github.com/lifekit-hq/finance-sentry/issues/803)) ([80aa7fb](https://github.com/lifekit-hq/finance-sentry/commit/80aa7fb551d71fe0e12babda45d3ae3b0347d646))
* **ci:** cap the no-mistakes backend test step's memory so it stops being OOM-killed ([#754](https://github.com/lifekit-hq/finance-sentry/issues/754)) ([179927e](https://github.com/lifekit-hq/finance-sentry/commit/179927ed57268a30c361e9bfd44e36fcbc26806a))
* **companion:** keep held-for-digest events out of the realtime pull ([#763](https://github.com/lifekit-hq/finance-sentry/issues/763)) ([76d75c4](https://github.com/lifekit-hq/finance-sentry/commit/76d75c4323f8e220d8688fd14e8b4cd9a83b7538))
* **docker:** set the real Google OAuth client id in the production secrets ([#818](https://github.com/lifekit-hq/finance-sentry/issues/818)) ([06b9133](https://github.com/lifekit-hq/finance-sentry/commit/06b913392faeed13828adfa248280a1b6f544af8))
* **events:** dedupe calendar day header and row titles ([#808](https://github.com/lifekit-hq/finance-sentry/issues/808)) ([54b9feb](https://github.com/lifekit-hq/finance-sentry/commit/54b9feb5ffdc8fee872dbb124dcf422d50d54bc8))
* **events:** stop outcome tag wrapping in Fired rows, mute not_delivered ([#802](https://github.com/lifekit-hq/finance-sentry/issues/802)) ([cdd70e1](https://github.com/lifekit-hq/finance-sentry/commit/cdd70e19808c3809ad2f81a1d0024bd5d9d56d0c))
* **frontend:** add All/In/Out type chips to Transactions ([#812](https://github.com/lifekit-hq/finance-sentry/issues/812)) ([7f3521e](https://github.com/lifekit-hq/finance-sentry/commit/7f3521e986340a4ed4d54bfb12a477b8c802afe1))
* **frontend:** adopt the phone overlay layout for the PWA shell ([#823](https://github.com/lifekit-hq/finance-sentry/issues/823)) ([a58b90a](https://github.com/lifekit-hq/finance-sentry/commit/a58b90a5e8d66c7e9adca6e560484cc981636863))
* **frontend:** apply stored and OS theme on guest pages ([#798](https://github.com/lifekit-hq/finance-sentry/issues/798)) ([4d5cbbc](https://github.com/lifekit-hq/finance-sentry/commit/4d5cbbcb47290bf57ece7d023556fe69128a5fa2))
* **frontend:** budgets over-budget copy reads "&lt;amount&gt; over · &lt;limit&gt; budget" ([#809](https://github.com/lifekit-hq/finance-sentry/issues/809)) ([0a6edf7](https://github.com/lifekit-hq/finance-sentry/commit/0a6edf7f0e6b2daa495262e284dac8542618691c))
* **frontend:** fit the phone PWA shell to the full viewport height ([#817](https://github.com/lifekit-hq/finance-sentry/issues/817)) ([53dfd41](https://github.com/lifekit-hq/finance-sentry/commit/53dfd41c110ffe2e906ef0aacbf0a88b5fe04a72))
* **frontend:** flatten Holdings group cards and shrink phone donut ([#815](https://github.com/lifekit-hq/finance-sentry/issues/815)) ([88094b0](https://github.com/lifekit-hq/finance-sentry/commit/88094b04b46fe91c09577825e54c414c8a94e1f2))
* **frontend:** header avatar uses profile name initials, falls back to email ([#813](https://github.com/lifekit-hq/finance-sentry/issues/813)) ([c8aefe5](https://github.com/lifekit-hq/finance-sentry/commit/c8aefe532f2ebfa87ab532eafe283d51c9eeaf93))
* **frontend:** label Later subscriptions and use ••• row menu ([#807](https://github.com/lifekit-hq/finance-sentry/issues/807)) ([56cdf53](https://github.com/lifekit-hq/finance-sentry/commit/56cdf533c5a1ae32c85f1e2651b53678f3b07a99))
* **frontend:** login phone gutter, sentence-case labels, Google button width ([#805](https://github.com/lifekit-hq/finance-sentry/issues/805)) ([bbe329d](https://github.com/lifekit-hq/finance-sentry/commit/bbe329dadc141d8afe77b0e83578a4536e2ebb14))
* **frontend:** make the active Accounts tab visibly distinct and aria-current ([#794](https://github.com/lifekit-hq/finance-sentry/issues/794)) ([a59b452](https://github.com/lifekit-hq/finance-sentry/commit/a59b452b53acd207284487206d439ebd65f15960))
* **frontend:** show Monobank, IBKR and Binance logos on Transactions rows ([#797](https://github.com/lifekit-hq/finance-sentry/issues/797)) ([cda2945](https://github.com/lifekit-hq/finance-sentry/commit/cda2945281abc974c2168e2fd232647f97c2fd0f))
* **frontend:** stop signed-out pages scrolling on iOS home-screen apps ([#827](https://github.com/lifekit-hq/finance-sentry/issues/827)) ([44746cd](https://github.com/lifekit-hq/finance-sentry/commit/44746cddb647ef400684ddc1b762ae49f7d7547c))
* **frontend:** stop the phone shell scrolling the document and clipping the tab bar ([#826](https://github.com/lifekit-hq/finance-sentry/issues/826)) ([1a69b7d](https://github.com/lifekit-hq/finance-sentry/commit/1a69b7d902bdd33dc40e021be03b56851f702296))
* **frontend:** use one shared page-container width across pages ([#814](https://github.com/lifekit-hq/finance-sentry/issues/814)) ([97495e7](https://github.com/lifekit-hq/finance-sentry/commit/97495e7601d922075699b9239690e2f9a9bc9bce))
* **mcp:** scope all MCP tools to the authenticated user ([#749](https://github.com/lifekit-hq/finance-sentry/issues/749)) ([8d2a9fb](https://github.com/lifekit-hq/finance-sentry/commit/8d2a9fbfc912f87b6df4cd38d72e39f26fd04b83))
* **research:** require 4 distinct stories for Google News thesis hits ([#790](https://github.com/lifekit-hq/finance-sentry/issues/790)) ([766e072](https://github.com/lifekit-hq/finance-sentry/commit/766e0724725d6d05401ea505cd9e436efa5c1ce5))
* **settings:** add back link to Settings and spacing on People page ([#810](https://github.com/lifekit-hq/finance-sentry/issues/810)) ([33b4511](https://github.com/lifekit-hq/finance-sentry/commit/33b45116dbf134b4888c5aeb6e43229218b490aa))
* **settings:** use labelled form fields and spacing on Settings page ([#804](https://github.com/lifekit-hq/finance-sentry/issues/804)) ([b560151](https://github.com/lifekit-hq/finance-sentry/commit/b560151e5b5f7166ff971e02c739d96163112287))
* **shell:** reserve clearance for the floating Ledger chat button ([#795](https://github.com/lifekit-hq/finance-sentry/issues/795)) ([2feebb0](https://github.com/lifekit-hq/finance-sentry/commit/2feebb05da0b13adce83d9120ddef59c7a4c82c7))


### Refactoring

* **auth:** make external sign-in provider-agnostic ([#820](https://github.com/lifekit-hq/finance-sentry/issues/820)) ([19e93a5](https://github.com/lifekit-hq/finance-sentry/commit/19e93a540258267ef184ddca116dd81d3153b6c6))
* **frontend:** use library controls for the last raw buttons and banner ([#830](https://github.com/lifekit-hq/finance-sentry/issues/830)) ([332ef36](https://github.com/lifekit-hq/finance-sentry/commit/332ef3630c9ff3816d9d40380dba18a39671be31))


### Documentation

* **qa:** correct QA test-account guidance and drop stale credentials ([#836](https://github.com/lifekit-hq/finance-sentry/issues/836)) ([7147ea0](https://github.com/lifekit-hq/finance-sentry/commit/7147ea0d7ab70ee0a5533f25e395d61f0677cfd3))

## [1.13.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.12.0...v1.13.0) (2026-09-29)


### Features

* **banksync:** monthly family clearing statement job and Telegram delivery ([#735](https://github.com/lifekit-hq/finance-sentry/issues/735)) ([b84da85](https://github.com/lifekit-hq/finance-sentry/commit/b84da85ff1bc86dc25ab3f0ce8ab3745bc0a868a))
* **docker:** add memory caps to every prod compose service ([#741](https://github.com/lifekit-hq/finance-sentry/issues/741)) ([a47a0f2](https://github.com/lifekit-hq/finance-sentry/commit/a47a0f284e3a650b0fc2385e4d2a59dd45ee65a9))


### Refactoring

* **docker:** move finance-sentry to lifekit-shared network ([#742](https://github.com/lifekit-hq/finance-sentry/issues/742)) ([3353bc6](https://github.com/lifekit-hq/finance-sentry/commit/3353bc6d9c0e772be8b2c6871667bdf93440e2e8))
* **integration:** narrow cross-module adapters to Domain.Ports read ports ([#673](https://github.com/lifekit-hq/finance-sentry/issues/673)) ([#737](https://github.com/lifekit-hq/finance-sentry/issues/737)) ([ba04abf](https://github.com/lifekit-hq/finance-sentry/commit/ba04abfa015ba0aa5dd9d521b1c929ae31bccd5e))

## [1.12.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.11.0...v1.12.0) (2026-09-28)


### Features

* **research:** add benchmark-relative thesis invalidation metric ([#729](https://github.com/lifekit-hq/finance-sentry/issues/729)) ([fb4ea04](https://github.com/lifekit-hq/finance-sentry/commit/fb4ea0467c23c6f3704d806c2ed657f388ec9453))
* **wealth:** backfill approximate net-worth history before first snapshot ([#734](https://github.com/lifekit-hq/finance-sentry/issues/734)) ([d9285e6](https://github.com/lifekit-hq/finance-sentry/commit/d9285e6724905f6d83bde2749bba4623fbfff866))


### Bug Fixes

* **risk:** let paper-sleeve promotions skip the real-book cash floor ([#728](https://github.com/lifekit-hq/finance-sentry/issues/728)) ([ef8b715](https://github.com/lifekit-hq/finance-sentry/commit/ef8b7157fe6244e7e06b47c0820b410ceb789714)), closes [#704](https://github.com/lifekit-hq/finance-sentry/issues/704)

## [1.11.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.10.0...v1.11.0) (2026-09-26)


### Features

* **435:** date-aware EUR reporting boundary (S3) ([#683](https://github.com/lifekit-hq/finance-sentry/issues/683)) ([ea1903a](https://github.com/lifekit-hq/finance-sentry/commit/ea1903afc3af5bb9cfcf8aabef1058400a83800b))
* **alerts:** auto-resolve alerts when the raising condition clears ([#419](https://github.com/lifekit-hq/finance-sentry/issues/419) S3) ([#701](https://github.com/lifekit-hq/finance-sentry/issues/701)) ([bffd437](https://github.com/lifekit-hq/finance-sentry/commit/bffd437cd85a628ca33379ea8accaed51a5d6925))
* **alerts:** daily age-based alert expiry job ([#419](https://github.com/lifekit-hq/finance-sentry/issues/419) S4) ([#703](https://github.com/lifekit-hq/finance-sentry/issues/703)) ([4ef9546](https://github.com/lifekit-hq/finance-sentry/commit/4ef9546ce08e81bc87a97a223b41877a78a4b873))
* **alerts:** occurrence counter and Defer lifecycle ([#419](https://github.com/lifekit-hq/finance-sentry/issues/419) S5) ([#709](https://github.com/lifekit-hq/finance-sentry/issues/709)) ([908b5af](https://github.com/lifekit-hq/finance-sentry/commit/908b5af3570c112c510ce0d3c34c76082c2acb1b))
* **architecture:** enforce namespace-level module boundaries (NetArchTest) ([#674](https://github.com/lifekit-hq/finance-sentry/issues/674)) ([081f64b](https://github.com/lifekit-hq/finance-sentry/commit/081f64b5ad1ba57a837e8839593388c294373492))
* **bank-sync:** add family clearing statement query ([#434](https://github.com/lifekit-hq/finance-sentry/issues/434) S2) ([#710](https://github.com/lifekit-hq/finance-sentry/issues/710)) ([5358bd4](https://github.com/lifekit-hq/finance-sentry/commit/5358bd4eb0aac57cd0e3164cbab608d331428945))
* **bank-sync:** counterparty expected monthly inflow + rent confirmation fields ([#434](https://github.com/lifekit-hq/finance-sentry/issues/434) S3) ([#715](https://github.com/lifekit-hq/finance-sentry/issues/715)) ([0e8659c](https://github.com/lifekit-hq/finance-sentry/commit/0e8659ccc864aba14cd67a734e4a4fcff2b7f2b7))
* **bank-sync:** native per-currency subtotals on counterparty monthly flow ([#705](https://github.com/lifekit-hq/finance-sentry/issues/705)) ([82f5cb7](https://github.com/lifekit-hq/finance-sentry/commit/82f5cb74d1de9f775aa9fbe0cb761c7e94c4841f)), closes [#434](https://github.com/lifekit-hq/finance-sentry/issues/434)
* **banksync:** push transaction filtering into SQL ([#418](https://github.com/lifekit-hq/finance-sentry/issues/418) S1) ([#702](https://github.com/lifekit-hq/finance-sentry/issues/702)) ([bc52ace](https://github.com/lifekit-hq/finance-sentry/commit/bc52ace94a5f6d793b742549a6d0d8f06465a6a5))
* **brokerage:** gate gain/loss output on a verified cost basis ([#688](https://github.com/lifekit-hq/finance-sentry/issues/688)) ([#720](https://github.com/lifekit-hq/finance-sentry/issues/720)) ([77dc657](https://github.com/lifekit-hq/finance-sentry/commit/77dc65719840c6aeebdb73e37974d86ad11987df))
* **brokerage:** IBKR Flex Web Service ingestion infrastructure ([#716](https://github.com/lifekit-hq/finance-sentry/issues/716)) ([1f531f6](https://github.com/lifekit-hq/finance-sentry/commit/1f531f6af65445d11a14edc36cb15348da0b42e5)), closes [#435](https://github.com/lifekit-hq/finance-sentry/issues/435)
* **brokerage:** persist IBKR Flex trade/cash history, daily sync + one-shot backfill ([#435](https://github.com/lifekit-hq/finance-sentry/issues/435) S5) ([#717](https://github.com/lifekit-hq/finance-sentry/issues/717)) ([7a998aa](https://github.com/lifekit-hq/finance-sentry/commit/7a998aad8842ecef927f30068da2f1bad0161f6b))
* **brokerage:** persist IBKR instrument identity and human-set tax classification ([#435](https://github.com/lifekit-hq/finance-sentry/issues/435) S4) ([#714](https://github.com/lifekit-hq/finance-sentry/issues/714)) ([622a688](https://github.com/lifekit-hq/finance-sentry/commit/622a6889c57393827d1f5c0f0a3efb84a4ed4120))
* **budgets:** add BudgetPace primitive ([#706](https://github.com/lifekit-hq/finance-sentry/issues/706)) ([40b34b7](https://github.com/lifekit-hq/finance-sentry/commit/40b34b7b49886ead09ae8178185d39aa1c523ed8)), closes [#433](https://github.com/lifekit-hq/finance-sentry/issues/433)
* **budgets:** alert when a monthly budget reaches 90% and 100% of its limit ([#666](https://github.com/lifekit-hq/finance-sentry/issues/666)) ([c3e7c58](https://github.com/lifekit-hq/finance-sentry/commit/c3e7c58e7018c9fe0c6f0cb69accd634eb52acbd))
* **budgets:** fire pace crossing on the budget breach job ([#433](https://github.com/lifekit-hq/finance-sentry/issues/433) S2) ([#708](https://github.com/lifekit-hq/finance-sentry/issues/708)) ([f6dcde5](https://github.com/lifekit-hq/finance-sentry/commit/f6dcde52332805b698a9417519ace51933c7a49d))
* **crypto-sync:** persist crypto fills to a new trades table ([#435](https://github.com/lifekit-hq/finance-sentry/issues/435) S1) ([#681](https://github.com/lifekit-hq/finance-sentry/issues/681)) ([30788ac](https://github.com/lifekit-hq/finance-sentry/commit/30788ac5c28cdfb96656826a29c1be15047c57a7))
* **crypto-sync:** soft-close closed crypto holdings instead of deleting them ([#435](https://github.com/lifekit-hq/finance-sentry/issues/435) S2) ([#682](https://github.com/lifekit-hq/finance-sentry/issues/682)) ([034d6c0](https://github.com/lifekit-hq/finance-sentry/commit/034d6c0ddd3c8ff4743eb0fc770dbc9946083862))
* **events:** add Events module with upcoming calendar, fired-events feed, MCP tools and SPA page ([#669](https://github.com/lifekit-hq/finance-sentry/issues/669)) ([81a1d41](https://github.com/lifekit-hq/finance-sentry/commit/81a1d419f4eb8a71f89c807a7d74511bd79d48d6))
* **mcp:** delegate list_transactions filtering to the transaction query ([#418](https://github.com/lifekit-hq/finance-sentry/issues/418) S2) ([#707](https://github.com/lifekit-hq/finance-sentry/issues/707)) ([7de9a83](https://github.com/lifekit-hq/finance-sentry/commit/7de9a83fd0f7dc267c59c6621202cd11466d4759))
* **mcp:** expose family clearing statement as an MCP tool ([#434](https://github.com/lifekit-hq/finance-sentry/issues/434) S4) ([#712](https://github.com/lifekit-hq/finance-sentry/issues/712)) ([480abf2](https://github.com/lifekit-hq/finance-sentry/commit/480abf21491e272673aca6f7126268b0eceeb7ac))
* **migrations:** halt startup on a failed migration instead of serving a half-migrated schema ([#667](https://github.com/lifekit-hq/finance-sentry/issues/667)) ([370b612](https://github.com/lifekit-hq/finance-sentry/commit/370b61280e980cbdaa7884903dcf49d49651b72f))
* **migrations:** report a never-migrated schema in the readiness check ([#670](https://github.com/lifekit-hq/finance-sentry/issues/670)) ([2c7aa70](https://github.com/lifekit-hq/finance-sentry/commit/2c7aa70691a51c3fa96a9ad057528a85751e052b))
* **observability:** give retried Hangfire jobs their own linked trace ([#668](https://github.com/lifekit-hq/finance-sentry/issues/668)) ([c20f7e2](https://github.com/lifekit-hq/finance-sentry/commit/c20f7e2fbc441f713cccbabdf6ce6e81aae2e88b))
* **research:** add intraday-move sentinel alerts for holdings and watchlist ([#665](https://github.com/lifekit-hq/finance-sentry/issues/665)) ([562865a](https://github.com/lifekit-hq/finance-sentry/commit/562865aa3cb99e9ca5cbb867e8d3ba4d63fe3297))
* **research:** retire thesis news sources when their thesis is deleted or drifts off-topic ([#662](https://github.com/lifekit-hq/finance-sentry/issues/662)) ([2074e6e](https://github.com/lifekit-hq/finance-sentry/commit/2074e6e7ab2a81a97f52b13b0d8d3fe174d65334))
* **wealth:** FIRE calculator, per-user assumptions, projection endpoint ([#713](https://github.com/lifekit-hq/finance-sentry/issues/713)) ([635aeeb](https://github.com/lifekit-hq/finance-sentry/commit/635aeebb408fb193e1d20e955ddc281d13624c2f)), closes [#433](https://github.com/lifekit-hq/finance-sentry/issues/433)


### Bug Fixes

* **alerts:** key provider-level SyncFailure alerts on the provider ([#419](https://github.com/lifekit-hq/finance-sentry/issues/419) S2) ([#684](https://github.com/lifekit-hq/finance-sentry/issues/684)) ([d7cfe35](https://github.com/lifekit-hq/finance-sentry/commit/d7cfe358aa8ba5ed0f9f97deddd38113d3666221))
* **alerts:** supersede an open job-failure alert instead of throwing on the next streak ([#671](https://github.com/lifekit-hq/finance-sentry/issues/671)) ([c500ceb](https://github.com/lifekit-hq/finance-sentry/commit/c500cebd5fd83565444252ddc137cbeaa969ca38))
* **alerts:** unread badge excludes resolved alerts ([#680](https://github.com/lifekit-hq/finance-sentry/issues/680)) ([8700daf](https://github.com/lifekit-hq/finance-sentry/commit/8700dafd2e116481e4fd5c6238bda51a4f686585)), closes [#419](https://github.com/lifekit-hq/finance-sentry/issues/419)
* **brokerage:** stop a single transient IBKR blip from alerting nightly ([#725](https://github.com/lifekit-hq/finance-sentry/issues/725)) ([084a412](https://github.com/lifekit-hq/finance-sentry/commit/084a4125caff2295c05dd2055bedc98f48c094be)), closes [#695](https://github.com/lifekit-hq/finance-sentry/issues/695)
* **ci:** run the declared dotnet test steps through the SDK image when dotnet is not on PATH ([#672](https://github.com/lifekit-hq/finance-sentry/issues/672)) ([7447291](https://github.com/lifekit-hq/finance-sentry/commit/7447291b42723ec8d5ce9fca81cd6582c1082971))
* **companion:** execute the notification policy on real settings, not an unsaved default ([#686](https://github.com/lifekit-hq/finance-sentry/issues/686)) ([#718](https://github.com/lifekit-hq/finance-sentry/issues/718)) ([0c6bd47](https://github.com/lifekit-hq/finance-sentry/commit/0c6bd47a4299ea9bbe8f468e394a60af038b33f3))
* **events:** give the scheduled wake-up an explicit verdict contract ([#721](https://github.com/lifekit-hq/finance-sentry/issues/721)) ([9d3ecbb](https://github.com/lifekit-hq/finance-sentry/commit/9d3ecbb11335bb88a455e8455a8472783cef9a7d)), closes [#687](https://github.com/lifekit-hq/finance-sentry/issues/687)
* **mcp:** classify get_cashflow_report through money-flow statistics ([#676](https://github.com/lifekit-hq/finance-sentry/issues/676)) ([e1fc59e](https://github.com/lifekit-hq/finance-sentry/commit/e1fc59e7ed2c1f4b2bf966f7b2a44d4b01e4703a))
* **migrations:** run Risk's schema before Research's M012 on fresh databases ([#664](https://github.com/lifekit-hq/finance-sentry/issues/664)) ([d20c82c](https://github.com/lifekit-hq/finance-sentry/commit/d20c82c936c3d2ddc9bd45d457fe6de7ef464221))
* **observability:** link a manual dashboard Requeue's trace like an automatic retry ([#616](https://github.com/lifekit-hq/finance-sentry/issues/616)) ([#677](https://github.com/lifekit-hq/finance-sentry/issues/677)) ([6449209](https://github.com/lifekit-hq/finance-sentry/commit/6449209832e59417fea25b2b9b73bed686c3c6b1))
* **research:** bring news-materiality detector back to its designed fire rate ([#723](https://github.com/lifekit-hq/finance-sentry/issues/723)) ([9f81085](https://github.com/lifekit-hq/finance-sentry/commit/9f81085ce18614922492c3403246022195389341)), closes [#693](https://github.com/lifekit-hq/finance-sentry/issues/693)
* **research:** reject thesis invalidation triggers that cannot be evaluated ([#724](https://github.com/lifekit-hq/finance-sentry/issues/724)) ([2132d51](https://github.com/lifekit-hq/finance-sentry/commit/2132d51ea26d71ac582bf4588c5301ed41b3963c)), closes [#692](https://github.com/lifekit-hq/finance-sentry/issues/692)
* **research:** surface provider failure on earnings/filings sources ([#679](https://github.com/lifekit-hq/finance-sentry/issues/679)) ([d8673c3](https://github.com/lifekit-hq/finance-sentry/commit/d8673c32e66820e8a65f1edfd70f2c87f10c7b57))
* **risk:** stop allocation-drift matching targets against the wrong taxonomy ([#722](https://github.com/lifekit-hq/finance-sentry/issues/722)) ([32bb7ff](https://github.com/lifekit-hq/finance-sentry/commit/32bb7fff600b88c82f3180816e5bc90671df5e8d)), closes [#690](https://github.com/lifekit-hq/finance-sentry/issues/690)
* **risk:** surface acknowledgement state and a reportable flag on policy violations ([#719](https://github.com/lifekit-hq/finance-sentry/issues/719)) ([8f00c36](https://github.com/lifekit-hq/finance-sentry/commit/8f00c3684fcd2a725d71cc4de037ed99678a47bb))
* **subscriptions:** match manual commitments by normalized merchant name ([#678](https://github.com/lifekit-hq/finance-sentry/issues/678)) ([7c2e7b4](https://github.com/lifekit-hq/finance-sentry/commit/7c2e7b4566d07ca4c91330d8a496ed8e8c99d7bb))


### Documentation

* **money-semantics:** neutral wording for the rent-fields note ([#711](https://github.com/lifekit-hq/finance-sentry/issues/711)) ([134812b](https://github.com/lifekit-hq/finance-sentry/commit/134812bd2eedf9a992c43cdca017db2cb375423b))

## [1.10.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.9.0...v1.10.0) (2026-09-21)


### Features

* **research:** add earnings-ahead detector job with EarningsAhead alerts ([#655](https://github.com/lifekit-hq/finance-sentry/issues/655)) ([f815ae7](https://github.com/lifekit-hq/finance-sentry/commit/f815ae7e81db297eda8df79d5f1566ccb1cf38d4))
* **research:** add hourly filing-watch job emitting FilingLanded alerts ([#656](https://github.com/lifekit-hq/finance-sentry/issues/656)) ([df3b189](https://github.com/lifekit-hq/finance-sentry/commit/df3b189a3e78d36b7fc36f24e6f9f314153e0044))
* **research:** add news-cluster detector with Google News RSS geopolitics source ([#660](https://github.com/lifekit-hq/finance-sentry/issues/660)) ([c7127e9](https://github.com/lifekit-hq/finance-sentry/commit/c7127e9c292befdb7f7b77ef202e4756ed9e29ae))


### Refactoring

* **421:** rename research/assets/{symbol}/ledger-read to /narrative (Principle VII) ([#646](https://github.com/lifekit-hq/finance-sentry/issues/646)) ([9d7f6f5](https://github.com/lifekit-hq/finance-sentry/commit/9d7f6f5a2079ec5962ad04e0eb507878d4101f5e))

## [1.9.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.8.0...v1.9.0) (2026-09-18)


### Features

* **048:** conform finance-sentry to the platform contract ([#639](https://github.com/lifekit-hq/finance-sentry/issues/639)) ([c065fff](https://github.com/lifekit-hq/finance-sentry/commit/c065fff011c494b4cd5f0b24e3e0472d63d9092a))
* **bank-sync:** discover new accounts on existing connections during scheduled sync ([#637](https://github.com/lifekit-hq/finance-sentry/issues/637)) ([d164b31](https://github.com/lifekit-hq/finance-sentry/commit/d164b310bdf1e8847dc60507f198313bd75ad9d2))
* **companion:** authenticate the agent wake and hold SyncFailure for the digest ([#641](https://github.com/lifekit-hq/finance-sentry/issues/641)) ([3f07f28](https://github.com/lifekit-hq/finance-sentry/commit/3f07f280cac8e6f12e1023d2c7f4b002d3637365))
* **crypto:** accumulate Revolut X cost basis from trades and keep venue fiat as venue cash ([#634](https://github.com/lifekit-hq/finance-sentry/issues/634)) ([8648734](https://github.com/lifekit-hq/finance-sentry/commit/8648734d599279162a899f6537728f9a362c39fb))
* **crypto:** sync Revolut X holdings behind a provider-keyed exchange seam ([#629](https://github.com/lifekit-hq/finance-sentry/issues/629)) ([2c8db0c](https://github.com/lifekit-hq/finance-sentry/commit/2c8db0ccf33a0df2fa9dc19e1b00bc3f9b848dae))
* **observability:** add HTTP trace spine (gateway -&gt; api -&gt; Npgsql) with trace ids in logs ([#628](https://github.com/lifekit-hq/finance-sentry/issues/628)) ([5b991a6](https://github.com/lifekit-hq/finance-sentry/commit/5b991a665d44e4e29e382c74ca40e5e4fbef8cbd))
* **observability:** propagate trace context into Hangfire jobs ([#632](https://github.com/lifekit-hq/finance-sentry/issues/632)) ([b3878a5](https://github.com/lifekit-hq/finance-sentry/commit/b3878a54b74a219eb602bf1ee75eb28dc188e413))
* **scanner:** gate the widened scan's alerts and prove the funnel end… ([#612](https://github.com/lifekit-hq/finance-sentry/issues/612)) ([e8616ff](https://github.com/lifekit-hq/finance-sentry/commit/e8616ff6dfec3b54aa6e5cad3c4d9266ee648534))


### Bug Fixes

* **agent:** never save a failed or silent agent turn as a Ledger read ([#636](https://github.com/lifekit-hq/finance-sentry/issues/636)) ([f31ed3e](https://github.com/lifekit-hq/finance-sentry/commit/f31ed3e26fd41d9f807d3777af650929f117f0a2)), closes [#635](https://github.com/lifekit-hq/finance-sentry/issues/635)
* **auth:** revoke refresh token on logout and honor configured JWT lifetime ([#638](https://github.com/lifekit-hq/finance-sentry/issues/638)) ([20a5501](https://github.com/lifekit-hq/finance-sentry/commit/20a5501edc850051c45a486a31b34541a5801fbf))
* **backend:** match OpenTelemetry Prometheus exporter for nuget minor/patch group ([#631](https://github.com/lifekit-hq/finance-sentry/issues/631)) ([5631bfc](https://github.com/lifekit-hq/finance-sentry/commit/5631bfc48ecf2f6d5cf83b67efc1e3eb09b2630a))
* **banksync:** keep digits-only last4 and link only after accounts exist ([#633](https://github.com/lifekit-hq/finance-sentry/issues/633)) ([1848a19](https://github.com/lifekit-hq/finance-sentry/commit/1848a19ce6888cf7b55c180e35a19f9c723d3545))
* **research:** stop a failed quote-cache write poisoning the thesis save ([#627](https://github.com/lifekit-hq/finance-sentry/issues/627)) ([403b1bd](https://github.com/lifekit-hq/finance-sentry/commit/403b1bd915d67fa47a2fa2e1994d98ff354c87cc)), closes [#626](https://github.com/lifekit-hq/finance-sentry/issues/626)


### Documentation

* **constitution:** add Principle VII — Ledger boundary (MCP-only tools, id-only hook, no Ledger-named endpoint) ([#640](https://github.com/lifekit-hq/finance-sentry/issues/640)) ([f55c87d](https://github.com/lifekit-hq/finance-sentry/commit/f55c87d38a0ccdef74f819eeeda5bf2259aab39c))

## [1.8.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.7.0...v1.8.0) (2026-09-14)


### Features

* **044:** classify counterparty flows per direction, drop netting ([#547](https://github.com/lifekit-hq/finance-sentry/issues/547)) ([69b811d](https://github.com/lifekit-hq/finance-sentry/commit/69b811dc785a47732bd28c9ff360108d35b153af))
* **432:** US2 cash-sweep proposal + US3 one-tap acknowledgement ([#549](https://github.com/lifekit-hq/finance-sentry/issues/549)) ([0cefaf2](https://github.com/lifekit-hq/finance-sentry/commit/0cefaf2b48f9c611fc4537ae67e54dd7815175b3))
* **554:** widen committed outflow to rent, loans and counterparty obligations ([#602](https://github.com/lifekit-hq/finance-sentry/issues/602)) ([cd73dd7](https://github.com/lifekit-hq/finance-sentry/commit/cd73dd7e0e7c584278e54e8966d30e6a2bf40449)), closes [#554](https://github.com/lifekit-hq/finance-sentry/issues/554)
* **576:** flow-breakdown drill-down — click a tile to audit its transactions ([#577](https://github.com/lifekit-hq/finance-sentry/issues/577)) ([5ceacae](https://github.com/lifekit-hq/finance-sentry/commit/5ceacae026af7e9b53a2418d86e75072f59d591a))
* **580:** exclude self-routed money via currency-scoped counterparty rules ([#583](https://github.com/lifekit-hq/finance-sentry/issues/583)) ([f9df3d8](https://github.com/lifekit-hq/finance-sentry/commit/f9df3d835f29fe71aea88c6bbb4bb43db1b58a00)), closes [#580](https://github.com/lifekit-hq/finance-sentry/issues/580)
* Merge origin/main into goal/issue-414 weekly performance brief ([#545](https://github.com/lifekit-hq/finance-sentry/issues/545)) ([28211c3](https://github.com/lifekit-hq/finance-sentry/commit/28211c3e5f4a0092691a02cf9db2bf4808471c73)), closes [#414](https://github.com/lifekit-hq/finance-sentry/issues/414)
* **research:** re-probe retired news sources so retirement is not permanent ([#588](https://github.com/lifekit-hq/finance-sentry/issues/588)) ([5fab4ec](https://github.com/lifekit-hq/finance-sentry/commit/5fab4ecb949647253762e87560c3af133d4ea07f))


### Bug Fixes

* **044:** align sentinel queries and thresholds to spec ([#548](https://github.com/lifekit-hq/finance-sentry/issues/548)) ([4de1810](https://github.com/lifekit-hq/finance-sentry/commit/4de1810594de147f33a99c60b00d90f5b79a6cac))
* **044:** count the mortgage as household spending and cover Maria's transliteration variants ([#575](https://github.com/lifekit-hq/finance-sentry/issues/575)) ([b9623ad](https://github.com/lifekit-hq/finance-sentry/commit/b9623adfc60cabbffca5bb7763d803a198df6ffb)), closes [#573](https://github.com/lifekit-hq/finance-sentry/issues/573)
* **044:** cover Latin-script family transfers and Revolut X in counterparty rules ([#572](https://github.com/lifekit-hq/finance-sentry/issues/572)) ([4d9aebd](https://github.com/lifekit-hq/finance-sentry/commit/4d9aebd12d1814556817a1640ffdb346db9d3542)), closes [#571](https://github.com/lifekit-hq/finance-sentry/issues/571)
* **044:** give M011/M012 data ops explicit column types so their SQL generates ([#566](https://github.com/lifekit-hq/finance-sentry/issues/566)) ([e9dd5ac](https://github.com/lifekit-hq/finance-sentry/commit/e9dd5ac6b78889ee7a260cc1428ee49813f4b57e)), closes [#565](https://github.com/lifekit-hq/finance-sentry/issues/565)
* **044:** make M011's FAMILY_SUPPORT category seed idempotent ([#568](https://github.com/lifekit-hq/finance-sentry/issues/568)) ([97320fc](https://github.com/lifekit-hq/finance-sentry/commit/97320fcf1f1e3c391bf91fc94e41e90b45ee1b6a)), closes [#567](https://github.com/lifekit-hq/finance-sentry/issues/567)
* **044:** reconcile BankSync snapshot with the model so M011/M012 apply ([#564](https://github.com/lifekit-hq/finance-sentry/issues/564)) ([63d8ddd](https://github.com/lifekit-hq/finance-sentry/commit/63d8dddbd2041ff6cb20cca4e4d1555e8748d405)), closes [#563](https://github.com/lifekit-hq/finance-sentry/issues/563)
* **044:** stop the FX-spread sentinel accusing banks over a stale rate ([#586](https://github.com/lifekit-hq/finance-sentry/issues/586)) ([74662de](https://github.com/lifekit-hq/finance-sentry/commit/74662de3580dcdc804223b0c5902e16ae1963727))
* **406:** add postinstall shim to patch @lifekit-hq/ui@0.2.0 stacked… ([#542](https://github.com/lifekit-hq/finance-sentry/issues/542)) ([996057b](https://github.com/lifekit-hq/finance-sentry/commit/996057b535ae5a793a4148478a3b35209921f938))
* **421:** dossier no-data state and a stale tag that fired before first… ([#546](https://github.com/lifekit-hq/finance-sentry/issues/546)) ([6d3172d](https://github.com/lifekit-hq/finance-sentry/commit/6d3172d8f92ab4f471921d652ea951d513ed18d7))
* **581:** consult the merchant-keyword bridge on the Monobank ingest path ([#582](https://github.com/lifekit-hq/finance-sentry/issues/582)) ([5c67e88](https://github.com/lifekit-hq/finance-sentry/commit/5c67e88dde7146caf944430727bea34b277b5bb3)), closes [#581](https://github.com/lifekit-hq/finance-sentry/issues/581)
* **alerts:** make the M003 acknowledgement migration discoverable by EF ([#555](https://github.com/lifekit-hq/finance-sentry/issues/555)) ([7f2c519](https://github.com/lifekit-hq/finance-sentry/commit/7f2c519dc90ec846912d3083338ab8cd8a629044))
* **bank-sync:** a credential write records the key version it encrypted under ([#610](https://github.com/lifekit-hq/finance-sentry/issues/610)) ([10e35b2](https://github.com/lifekit-hq/finance-sentry/commit/10e35b281e134cca112a4e40206f274c57f6c9d1))
* **bank-sync:** reconcile AIB's rewritten settlements and retire own-account routing ([#607](https://github.com/lifekit-hq/finance-sentry/issues/607)) ([db50e19](https://github.com/lifekit-hq/finance-sentry/commit/db50e197d67ef76fae879a436f3e455da16aca46))
* **ci:** close the gate holes that let unvalidated PRs merge ([#562](https://github.com/lifekit-hq/finance-sentry/issues/562)) ([57a691b](https://github.com/lifekit-hq/finance-sentry/commit/57a691b30222a1128d480dc284e9529044554072)), closes [#561](https://github.com/lifekit-hq/finance-sentry/issues/561)
* **ci:** release workflows act through the release bot app token so the release PR can merge ([#623](https://github.com/lifekit-hq/finance-sentry/issues/623)) ([#624](https://github.com/lifekit-hq/finance-sentry/issues/624)) ([bfd0f23](https://github.com/lifekit-hq/finance-sentry/commit/bfd0f23e10e9501deec8a44b7c4333a18d22e6f1))
* **encryption:** stop encrypting bank credentials with a published key ([#493](https://github.com/lifekit-hq/finance-sentry/issues/493)) ([#609](https://github.com/lifekit-hq/finance-sentry/issues/609)) ([c25e86d](https://github.com/lifekit-hq/finance-sentry/commit/c25e86d64ec60edc43c41152f6434642c905192c))
* **mcp:** keep worker-role registrations out of the MCP host ([#613](https://github.com/lifekit-hq/finance-sentry/issues/613)) ([#614](https://github.com/lifekit-hq/finance-sentry/issues/614)) ([7df1edc](https://github.com/lifekit-hq/finance-sentry/commit/7df1edce14c154a4de6aa839d29abf6fb645dd68))
* **research:** self-heal the TrendForce source off its stale seeded URL ([#552](https://github.com/lifekit-hq/finance-sentry/issues/552)) ([8beec79](https://github.com/lifekit-hq/finance-sentry/commit/8beec790d440f4a403f0e96e45d510c6ff8c0c20)), closes [#318](https://github.com/lifekit-hq/finance-sentry/issues/318)
* **sentinels:** drop the lookback widening that selected the same rows ([#606](https://github.com/lifekit-hq/finance-sentry/issues/606)) ([3090fd9](https://github.com/lifekit-hq/finance-sentry/commit/3090fd91abb40b468d15b382e50a4373d3eecd1f))
* **specify:** untrack the per-checkout feature.json pointer ([#556](https://github.com/lifekit-hq/finance-sentry/issues/556)) ([59676a6](https://github.com/lifekit-hq/finance-sentry/commit/59676a601a0daeab2fda271952f376b3550ac444))


### Refactoring

* **553:** one ordered categorization ladder on every ingest path ([#601](https://github.com/lifekit-hq/finance-sentry/issues/601)) ([7d2a779](https://github.com/lifekit-hq/finance-sentry/commit/7d2a7795b71bfa48fc93eac52c653c5547379f0f))
* **554:** one key seam and a race-safe write behind committed pins ([#605](https://github.com/lifekit-hq/finance-sentry/issues/605)) ([c3a5853](https://github.com/lifekit-hq/finance-sentry/commit/c3a5853d74222346d909707990d4d68c6acf14f3))


### Documentation

* **538:** repoint M004's rounding reference after the recognizer move ([#550](https://github.com/lifekit-hq/finance-sentry/issues/550)) ([718a399](https://github.com/lifekit-hq/finance-sentry/commit/718a399d49ae95c051011dd2a45723f3031a022b))
* **agents:** correct two stale sandbox frontend setup steps ([#551](https://github.com/lifekit-hq/finance-sentry/issues/551)) ([e9de3ed](https://github.com/lifekit-hq/finance-sentry/commit/e9de3ed82e601a99f2462772b8cb2ed52ba8f03d))
* point agents at the vault for project memory ([#622](https://github.com/lifekit-hq/finance-sentry/issues/622)) ([f7d696a](https://github.com/lifekit-hq/finance-sentry/commit/f7d696a1d411d3450e2315939d2e3be3c3c09006))
* squash PR titles must carry the branch's highest-ranked commit type ([#570](https://github.com/lifekit-hq/finance-sentry/issues/570)) ([f6e705d](https://github.com/lifekit-hq/finance-sentry/commit/f6e705da7eca0a0766485029ef14cd4f16615823))

## [1.7.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.6.0...v1.7.0) (2026-08-31)


### Features

* **ci:** dependency updates, vuln gates, and SSH.NET CVE fix ([#510](https://github.com/lifekit-hq/finance-sentry/issues/510)) ([#514](https://github.com/lifekit-hq/finance-sentry/issues/514)) ([30c22a0](https://github.com/lifekit-hq/finance-sentry/commit/30c22a09921cc8cc5aa0930fc8921303d8925152))
* **dashboard:** one shared time range drives every widget, default 3M ([#533](https://github.com/lifekit-hq/finance-sentry/issues/533)) ([63f135d](https://github.com/lifekit-hq/finance-sentry/commit/63f135d40d864f61e9b5c1605075056be3b0e279))
* **deploy:** host-level uptime probe with Telegram alerting ([#511](https://github.com/lifekit-hq/finance-sentry/issues/511)) ([#512](https://github.com/lifekit-hq/finance-sentry/issues/512)) ([7bddc01](https://github.com/lifekit-hq/finance-sentry/commit/7bddc01ca00d7dc0816b8c060eaf05180a88ca50))
* **e2e:** live smoke suite against the deployed VPS stack ([#503](https://github.com/lifekit-hq/finance-sentry/issues/503)) ([#504](https://github.com/lifekit-hq/finance-sentry/issues/504)) ([9fcff5c](https://github.com/lifekit-hq/finance-sentry/commit/9fcff5c9ae5edc55b43d38fd7099c4dbd5194019))


### Bug Fixes

* **bank-sync:** actually publish AccountSyncCompletedEvent after a successful sync ([#536](https://github.com/lifekit-hq/finance-sentry/issues/536)) ([e0bcce9](https://github.com/lifekit-hq/finance-sentry/commit/e0bcce9c03bcc65b87083bca375c0da35f541f0b))
* **bank-sync:** auto-discover TrueLayer credit cards during scheduled sync ([#532](https://github.com/lifekit-hq/finance-sentry/issues/532)) ([f215523](https://github.com/lifekit-hq/finance-sentry/commit/f215523ed192cb1ad1d6037c8f2e4d6cc2f20ac6))
* **bank-sync:** credit-card accounting, pending outflow, live net-worth snapshots ([#531](https://github.com/lifekit-hq/finance-sentry/issues/531)) ([7c85cea](https://github.com/lifekit-hq/finance-sentry/commit/7c85cea24b64e171225684d0155f94f640ea1074))
* **bank-sync:** re-observe settled transactions and pair pending transfer legs ([#535](https://github.com/lifekit-hq/finance-sentry/issues/535)) ([0fd4b32](https://github.com/lifekit-hq/finance-sentry/commit/0fd4b32a03b55da61e0d7b01c89e8cec5b72a893))
* **ci:** backend coverage was never collected; run all suites + ratchet gate ([#509](https://github.com/lifekit-hq/finance-sentry/issues/509)) ([#521](https://github.com/lifekit-hq/finance-sentry/issues/521)) ([ce1ec0a](https://github.com/lifekit-hq/finance-sentry/commit/ce1ec0a0e863eb9ddf8b1468ff9c13d361d4a2d2))
* **core:** treat credit-card balances as liabilities in net-total aggregations ([#498](https://github.com/lifekit-hq/finance-sentry/issues/498)) ([#499](https://github.com/lifekit-hq/finance-sentry/issues/499)) ([99e8f15](https://github.com/lifekit-hq/finance-sentry/commit/99e8f1591206c634d19ab92fd90ca736c09b1cad))
* **dashboard:** chart complete months only, retire the Income page ([#537](https://github.com/lifekit-hq/finance-sentry/issues/537)) ([27d935f](https://github.com/lifekit-hq/finance-sentry/commit/27d935f82112a7d52cb4d2da75ae61ab6d9278f0))
* **deploy:** probe install no longer trips errexit on an empty crontab ([#511](https://github.com/lifekit-hq/finance-sentry/issues/511)) ([#513](https://github.com/lifekit-hq/finance-sentry/issues/513)) ([3b9a915](https://github.com/lifekit-hq/finance-sentry/commit/3b9a9151bb150c74c70526e59581bbe8028b95a2))
* **docker:** apk upgrade runtime stage to clear Trivy HIGH CVEs ([#530](https://github.com/lifekit-hq/finance-sentry/issues/530)) ([3101b98](https://github.com/lifekit-hq/finance-sentry/commit/3101b983a9d776964b1149cdfd37955ae3635141))
* **docker:** serialize the shared NuGet cache mount (sharing=locked) ([#529](https://github.com/lifekit-hq/finance-sentry/issues/529)) ([bbd13f9](https://github.com/lifekit-hq/finance-sentry/commit/bbd13f9f8e7aec45e440c50186c598a67fc7d123))
* **e2e:** match the dashboard aggregated mock with its new ?months param ([#534](https://github.com/lifekit-hq/finance-sentry/issues/534)) ([72adf79](https://github.com/lifekit-hq/finance-sentry/commit/72adf7937808125af162622f5af0bb6d59ea9be7))


### Refactoring

* **budgets:** decouple from BankSync via Core read port + module-boundary arch test ([#501](https://github.com/lifekit-hq/finance-sentry/issues/501)) ([1d50f98](https://github.com/lifekit-hq/finance-sentry/commit/1d50f9810111c1cda5e025fb89a1d22a876c54ed))


### Documentation

* devclaw work-item issue template (spec 024 — the issue is the contract) ([#490](https://github.com/lifekit-hq/finance-sentry/issues/490)) ([fad5771](https://github.com/lifekit-hq/finance-sentry/commit/fad5771b7345c2dc364af25b9b9f0428d1131f47))
* infrastructure-catalog rule — infra changes update lifekit-dashboard's infra.json ([#526](https://github.com/lifekit-hq/finance-sentry/issues/526)) ([35486a3](https://github.com/lifekit-hq/finance-sentry/commit/35486a378fa20a5fb5aa81595d11889aee5e43fa))
* **specs:** flip 021 + 039 Status to Implemented ([#497](https://github.com/lifekit-hq/finance-sentry/issues/497)) ([609a6be](https://github.com/lifekit-hq/finance-sentry/commit/609a6be34693af411d5089619db71f8e51681bb8))

## [1.6.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.5.0...v1.6.0) (2026-08-28)


### Features

* **462:** dashboard drill-downs and Income page ([#476](https://github.com/lifekit-hq/finance-sentry/issues/476)) ([9f1d343](https://github.com/lifekit-hq/finance-sentry/commit/9f1d34335097cd51732c2ee4486df6e42151c3bf))
* **frontend:** consume @lifekit-hq/* from GitHub Packages — remove the in-repo dsdevq-common library ([#471](https://github.com/lifekit-hq/finance-sentry/issues/471)) ([d4fd182](https://github.com/lifekit-hq/finance-sentry/commit/d4fd182bc06e5a43470140db0dc6bf2463be9aa0)), closes [#469](https://github.com/lifekit-hq/finance-sentry/issues/469)
* **fx:** historical exchange rates from NBU and ECB ([#488](https://github.com/lifekit-hq/finance-sentry/issues/488)) ([654c671](https://github.com/lifekit-hq/finance-sentry/commit/654c671c519deeed2203de30925febe0fec1e9d0)), closes [#487](https://github.com/lifekit-hq/finance-sentry/issues/487)
* **subscriptions:** count installments in spend totals, annualized by remaining payments ([#486](https://github.com/lifekit-hq/finance-sentry/issues/486)) ([e8d8e39](https://github.com/lifekit-hq/finance-sentry/commit/e8d8e393bb9dc6f5db0c91869eb2e3c392032337)), closes [#485](https://github.com/lifekit-hq/finance-sentry/issues/485)
* **subscriptions:** show what exchange-rate movement does to installment cost ([#489](https://github.com/lifekit-hq/finance-sentry/issues/489)) ([5662f31](https://github.com/lifekit-hq/finance-sentry/commit/5662f31bc470c1ea4d7d6d5a3f6d0b9bbfd56dc1)), closes [#487](https://github.com/lifekit-hq/finance-sentry/issues/487)


### Bug Fixes

* **dashboard:** exclude the in-progress month from the savings-rate chart ([#458](https://github.com/lifekit-hq/finance-sentry/issues/458)) ([7c00716](https://github.com/lifekit-hq/finance-sentry/commit/7c00716438fbfdf10c9f5e1ad97247c3ad3d2da0)), closes [#457](https://github.com/lifekit-hq/finance-sentry/issues/457)
* **e2e:** drop the sandbox libXfixes hack from playwright.config.ts ([#478](https://github.com/lifekit-hq/finance-sentry/issues/478)) ([8956345](https://github.com/lifekit-hq/finance-sentry/commit/895634553951be1616715d805d32ca106e3c97f8))
* **frontend:** repair [@dsdevq-common](https://github.com/dsdevq-common) imports left by the stale fs[#476](https://github.com/lifekit-hq/finance-sentry/issues/476) goal branch ([#477](https://github.com/lifekit-hq/finance-sentry/issues/477)) ([ae8f6cd](https://github.com/lifekit-hq/finance-sentry/commit/ae8f6cddce1f5e64ed5531e2fd36e4b9f5d2965d))
* **subscriptions:** per-plan installment identity, amount clustering, detection on sync ([#483](https://github.com/lifekit-hq/finance-sentry/issues/483)) ([ee685e3](https://github.com/lifekit-hq/finance-sentry/commit/ee685e337870c0745329db837d8b8534dc8086d6)), closes [#482](https://github.com/lifekit-hq/finance-sentry/issues/482)
* **thesis-monitor:** anchor price_drawdown to entry price; clear orphaned breaks on trigger removal ([#475](https://github.com/lifekit-hq/finance-sentry/issues/475)) ([939d7be](https://github.com/lifekit-hq/finance-sentry/commit/939d7becad6075c27bc68e829e072fc50ba7c60d)), closes [#474](https://github.com/lifekit-hq/finance-sentry/issues/474)

## [1.5.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.4.0...v1.5.0) (2026-08-24)


### Features

* **liquidity:** 30-day cash-flow projection + shortfall sentinel (041) ([185efed](https://github.com/lifekit-hq/finance-sentry/commit/185efedb67284ba12db8a927c50780dffa86faf7))

## [1.4.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.3.0...v1.4.0) (2026-08-22)


### Features

* Implement finance-sentry [#412](https://github.com/lifekit-hq/finance-sentry/issues/412) — book-vs-benchmark TWR scoreboard… ([#451](https://github.com/lifekit-hq/finance-sentry/issues/451)) ([6e51a78](https://github.com/lifekit-hq/finance-sentry/commit/6e51a78ca22f4937688edad0d8dd17aac329d408))

## [1.3.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.2.0...v1.3.0) (2026-08-19)


### Features

* Implement lifekit-hq/finance-sentry issue [#411](https://github.com/lifekit-hq/finance-sentry/issues/411): a canonical… ([#447](https://github.com/lifekit-hq/finance-sentry/issues/447)) ([2cdc8b6](https://github.com/lifekit-hq/finance-sentry/commit/2cdc8b69e534353edabe85c83b860624809724d2))

## [1.2.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.1.0...v1.2.0) (2026-08-12)


### Features

* **ci:** weekly automated releases — merge the Release Please PR on a Monday cron ([#408](https://github.com/lifekit-hq/finance-sentry/issues/408)) ([47114f6](https://github.com/lifekit-hq/finance-sentry/commit/47114f6631968dd4e89420e2b31b7cc2ff8f14d2))


### Bug Fixes

* **monobank:** window incremental statement fetches to 31 days ([#410](https://github.com/lifekit-hq/finance-sentry/issues/410)) ([7e51b72](https://github.com/lifekit-hq/finance-sentry/commit/7e51b728db4928b0b20e800fb2bfb10e3c6a7cf3))


### Documentation

* **032:** spec — agent-as-code (Ledger definition lives in the repo) ([#441](https://github.com/lifekit-hq/finance-sentry/issues/441)) ([a3fabb9](https://github.com/lifekit-hq/finance-sentry/commit/a3fabb9229cec4c2aa75cead46925b16aa67f320))
* adopt naming & planning conventions (branches, issues, milestones, project fields) ([#427](https://github.com/lifekit-hq/finance-sentry/issues/427)) ([078991f](https://github.com/lifekit-hq/finance-sentry/commit/078991f93dbb88bff1a36aceeba86fa3aad7acf1))
* CLAUDE.md diet — 424→101 lines; split into docs/claude/, stop speckit appends ([#436](https://github.com/lifekit-hq/finance-sentry/issues/436)) ([80ceb7d](https://github.com/lifekit-hq/finance-sentry/commit/80ceb7d5dd0914e62290edcf131121496356ee90))
* land draft specs 034 (research-rag) + 038 (earnings-stance-engine) on main ([#442](https://github.com/lifekit-hq/finance-sentry/issues/442)) ([ccddc74](https://github.com/lifekit-hq/finance-sentry/commit/ccddc7449db97e3f1222585ee8719fd9e90710bc))

## [1.1.0](https://github.com/lifekit-hq/finance-sentry/compare/v1.0.0...v1.1.0) (2026-08-12)


### Features

* **021:** market regime scanner — VIX + FRED curve, orthogonal axes, get_market_regime(), 019 coupling ([#386](https://github.com/lifekit-hq/finance-sentry/issues/386)) ([e795895](https://github.com/lifekit-hq/finance-sentry/commit/e795895560439ba85c95074499de4104d045be04))
* **024:** data retention & verified off-host backups ([#367](https://github.com/lifekit-hq/finance-sentry/issues/367)) ([84922b1](https://github.com/lifekit-hq/finance-sentry/commit/84922b176ea2b0a06518cc9189f9a76a2492873c))
* **025:** edge gateway — YARP reverse proxy (additive, no cutover) ([#383](https://github.com/lifekit-hq/finance-sentry/issues/383)) ([64b2dee](https://github.com/lifekit-hq/finance-sentry/commit/64b2dee1a9b55d090ae6a7515843ab849b51e4c1))
* **039:** IPS/Risk boundary cleanup — single home per policy concept ([#382](https://github.com/lifekit-hq/finance-sentry/issues/382)) ([190fb31](https://github.com/lifekit-hq/finance-sentry/commit/190fb3144fb29ea9416bd2685210c781c7979732))
* **040:** adopt Deep Chat for the Ledger chat UI (cmn-chat) ([#392](https://github.com/lifekit-hq/finance-sentry/issues/392)) ([f724200](https://github.com/lifekit-hq/finance-sentry/commit/f7242006c4c33e2fbf43e06f67ab4277c4746ead))
* **040:** in-app finance agent — browser Ledger (US2/US3) over MCP tool surface ([#389](https://github.com/lifekit-hq/finance-sentry/issues/389)) ([dc97790](https://github.com/lifekit-hq/finance-sentry/commit/dc977901ed09ec939f6198d1f8a11dc0a406c89e))
* **040:** OpenClaw-backed Ledger brain + floating chat widget ([#390](https://github.com/lifekit-hq/finance-sentry/issues/390)) ([2590eb6](https://github.com/lifekit-hq/finance-sentry/commit/2590eb64f6f5e4e31c216a7341d5686df885a4fa))
* **040:** US1 — Ledger persona as code (core + OpenClaw/browser adapters) ([#388](https://github.com/lifekit-hq/finance-sentry/issues/388)) ([889a06a](https://github.com/lifekit-hq/finance-sentry/commit/889a06a01307ad83b825c4040950b62112a3b88b))
* **accounts:** merge Investments into Accounts as tabs; drop duplicate donut ([#379](https://github.com/lifekit-hq/finance-sentry/issues/379)) ([915c34d](https://github.com/lifekit-hq/finance-sentry/commit/915c34d6f5e8e363f6dd3054e0da24a315910239))
* **categorization:** seed common IE merchants for the TrueLayer no-MCC fallback ([#365](https://github.com/lifekit-hq/finance-sentry/issues/365)) ([d8173a5](https://github.com/lifekit-hq/finance-sentry/commit/d8173a567952ee86b3f67c17c5ec2d71999df402))
* **dashboard:** restore income analytics now that income is classified ([#376](https://github.com/lifekit-hq/finance-sentry/issues/376)) ([fe17121](https://github.com/lifekit-hq/finance-sentry/commit/fe17121a27d94fc731276a84665b585198d95c4e))
* **dashboard:** time-based analytics — stacked net worth, cash-flow & savings bars ([#371](https://github.com/lifekit-hq/finance-sentry/issues/371)) ([03c0b46](https://github.com/lifekit-hq/finance-sentry/commit/03c0b4642ed7c1d47c9f1d0a5d44116af2ddb9c4))
* **ia:** split Accounts vs Investments; drop duplicated allocation view ([#370](https://github.com/lifekit-hq/finance-sentry/issues/370)) ([cd23b77](https://github.com/lifekit-hq/finance-sentry/commit/cd23b77fc2798f9e38f2662d33e8981171522f05))
* **ibkr:** surface uninvested cash from the IBKR ledger ([#375](https://github.com/lifekit-hq/finance-sentry/issues/375)) ([d278bf0](https://github.com/lifekit-hq/finance-sentry/commit/d278bf08438f64cea15e69944e6a01e72b44fd87))
* **investments:** apply net-worth hero to the Investments header ([#378](https://github.com/lifekit-hq/finance-sentry/issues/378)) ([61a8e03](https://github.com/lifekit-hq/finance-sentry/commit/61a8e037945b0b9f382513ff3b3751f0d52ec3f9))
* **monobank:** group currency sub-accounts under their physical card ([#366](https://github.com/lifekit-hq/finance-sentry/issues/366)) ([96073a7](https://github.com/lifekit-hq/finance-sentry/commit/96073a748a5ffef2162514658027e10d19d1e198))
* **ui:** internal scroll + sticky header for data pages ([#380](https://github.com/lifekit-hq/finance-sentry/issues/380)) ([2b99047](https://github.com/lifekit-hq/finance-sentry/commit/2b9904705364fe3dc423e6ed457aa30294e89368))
* **ui:** subtle theme-aware scrollbars ([#381](https://github.com/lifekit-hq/finance-sentry/issues/381)) ([0f98962](https://github.com/lifekit-hq/finance-sentry/commit/0f9896234d89643eba7c94820ac6b526c49a9c62))
* **wealth:** surface stale bank connections; stop them faking net-worth moves ([#363](https://github.com/lifekit-hq/finance-sentry/issues/363)) ([b516653](https://github.com/lifekit-hq/finance-sentry/commit/b5166533fa73179fd05c13317f81968972a722ea))


### Bug Fixes

* **024:** retention module governs its own run-record tables ([#368](https://github.com/lifekit-hq/finance-sentry/issues/368)) ([8a3edb6](https://github.com/lifekit-hq/finance-sentry/commit/8a3edb6799f6ed75650bc25447ae56f3974c7d3e))
* **025:** allow gateway host in dev-server so SPA routes through the gateway ([#384](https://github.com/lifekit-hq/finance-sentry/issues/384)) ([a0ac3b9](https://github.com/lifekit-hq/finance-sentry/commit/a0ac3b9f2417e2e1036b3d45778b39f81ce1d743))
* **039:** register cross-module ports in the MCP host via shared FinanceSentry.Integration lib ([#387](https://github.com/lifekit-hq/finance-sentry/issues/387)) ([a260d0b](https://github.com/lifekit-hq/finance-sentry/commit/a260d0b8cac8066db79916383ffeb78f419779bf))
* **040:** make &lt;deep-chat&gt; fill its container (input at bottom) ([#394](https://github.com/lifekit-hq/finance-sentry/issues/394)) ([02786a7](https://github.com/lifekit-hq/finance-sentry/commit/02786a74be24f979dddd36ff602aa9be0ee35265))
* **040:** render &lt;deep-chat&gt; only after its bundle defines the element ([#393](https://github.com/lifekit-hq/finance-sentry/issues/393)) ([c7eb0af](https://github.com/lifekit-hq/finance-sentry/commit/c7eb0af14a5f32bbe0f79c903f23aafab8d609bf))
* **040:** suppress OpenClaw NO_REPLY sentinel in browser Ledger chat ([#391](https://github.com/lifekit-hq/finance-sentry/issues/391)) ([4fc13f1](https://github.com/lifekit-hq/finance-sentry/commit/4fc13f10eeb5fbadaeaa9d841c7b6410c79d5d61))
* **accounts:** USD-correct monthly outflow; rebuild net-worth hero ([#377](https://github.com/lifekit-hq/finance-sentry/issues/377)) ([713734d](https://github.com/lifekit-hq/finance-sentry/commit/713734dc4515f950707e69300a0067c55228a33e))
* **bank-sync,research:** map Monobank 403 to token-invalid; strip MarketBeat promo from firm names (M011 data repair) ([#361](https://github.com/lifekit-hq/finance-sentry/issues/361)) ([e132154](https://github.com/lifekit-hq/finance-sentry/commit/e1321546973fcc989a5ffaaf6750ba6a0bcb5741))
* **bank-sync:** detect cross-currency internal transfers ([#403](https://github.com/lifekit-hq/finance-sentry/issues/403)) ([950cedc](https://github.com/lifekit-hq/finance-sentry/commit/950cedcb9a3ae4bd972ff2ac257ac27143377b44))
* **bank-sync:** per-account transaction-sync watermark — white card never synced ([#405](https://github.com/lifekit-hq/finance-sentry/issues/405)) ([ec8228b](https://github.com/lifekit-hq/finance-sentry/commit/ec8228b6f3ec36920edd050d223e304974382e38))
* **categorization:** classify external "Payment from" credits as income, not transfer ([#374](https://github.com/lifekit-hq/finance-sentry/issues/374)) ([68e5e80](https://github.com/lifekit-hq/finance-sentry/commit/68e5e80c9937dde79f8c74c5ba1116b7e3d9ca20))
* **connect:** reset error state on navigation, preserve form on failed submit, fix error-code resolution ([#362](https://github.com/lifekit-hq/finance-sentry/issues/362)) ([d143076](https://github.com/lifekit-hq/finance-sentry/commit/d143076670da6eab0df021adde74c8d62221fcf9))
* **currency:** convert to USD before every cross-currency aggregation ([#357](https://github.com/lifekit-hq/finance-sentry/issues/357)) ([f1bb92b](https://github.com/lifekit-hq/finance-sentry/commit/f1bb92b2b5d53655582ec42784dba35424434b5e))
* dashboard KPI layout-shift on range change; harden deploy against api race ([#373](https://github.com/lifekit-hq/finance-sentry/issues/373)) ([662cc10](https://github.com/lifekit-hq/finance-sentry/commit/662cc1021bdf0e7d72e79fb6b41f3887ba9de8d7))
* **dashboard:** month chart labels read as dates — 'Jun 26' → "Jun '26" ([#398](https://github.com/lifekit-hq/finance-sentry/issues/398)) ([315b517](https://github.com/lifekit-hq/finance-sentry/commit/315b5174a7a08c1608ec8b57c89f2285dead2404))
* **dashboard:** window Top Spending Categories to 6 months, not all-time ([#404](https://github.com/lifekit-hq/finance-sentry/issues/404)) ([d08084f](https://github.com/lifekit-hq/finance-sentry/commit/d08084fbdc00734ffb20ea32141fe9613dc6ec37))
* **holdings:** show only provider-backed P&L; fix Monobank card indent ([#369](https://github.com/lifekit-hq/finance-sentry/issues/369)) ([6385f83](https://github.com/lifekit-hq/finance-sentry/commit/6385f833e610f61a28d55f64de2fae9f70d2d2fc))
* **mcp:** unify cash definition between get_portfolio_snapshot and allocation drift ([#397](https://github.com/lifekit-hq/finance-sentry/issues/397)) ([26c947c](https://github.com/lifekit-hq/finance-sentry/commit/26c947cb9ae31430e66e85c90598a474e7eb81a3))
* **subscriptions:** update list and summary in place on dismiss/restore ([#359](https://github.com/lifekit-hq/finance-sentry/issues/359)) ([5b992df](https://github.com/lifekit-hq/finance-sentry/commit/5b992df1d0fd918166588c4efbfd211be163eead))
* **tests:** add AmountUsd arg to GlobalTransactionDto test builders ([38ab03f](https://github.com/lifekit-hq/finance-sentry/commit/38ab03f6953b08edc3ef310411624614129fb59e))
* **ui:** make cmn-dialog viewport-safe below 512px ([#360](https://github.com/lifekit-hq/finance-sentry/issues/360)) ([443a188](https://github.com/lifekit-hq/finance-sentry/commit/443a18826db2aa0e875f56a3cd4d34fd0eef4d73))
* **ui:** premium theme + honest dashboard; drop charts built on absent income ([#372](https://github.com/lifekit-hq/finance-sentry/issues/372)) ([93d02da](https://github.com/lifekit-hq/finance-sentry/commit/93d02dacf9efccf30ae1608e03d176aab6805667))


### Documentation

* **011:** sign off T067 — 4 QA-sweep bugs fixed and re-verified ([#364](https://github.com/lifekit-hq/finance-sentry/issues/364)) ([56cd192](https://github.com/lifekit-hq/finance-sentry/commit/56cd192dd28cf4fdb4568ce9830085c5ed5cb694))
* **025:** record fast-fail as known limitation, deferred to 027-k8s ([#385](https://github.com/lifekit-hq/finance-sentry/issues/385)) ([48ae4e5](https://github.com/lifekit-hq/finance-sentry/commit/48ae4e5d062f5fa9ea214783284878db93e8b014))
* **040:** T028 QA passed against prod — feature 040 complete ([#396](https://github.com/lifekit-hq/finance-sentry/issues/396)) ([28a9fca](https://github.com/lifekit-hq/finance-sentry/commit/28a9fca6e7f2c43a381939cf82025646e390009a))
* drop stale 'known broken' note — those specs were deleted in April ([#402](https://github.com/lifekit-hq/finance-sentry/issues/402)) ([de1eed1](https://github.com/lifekit-hq/finance-sentry/commit/de1eed1c08f091b7a5dbfd1ee4878eb32ed6b85e))
* **qa:** record 2026-08-06 QA sweep results for 008/014/030/036, annotate 011 T067 ([#358](https://github.com/lifekit-hq/finance-sentry/issues/358)) ([09afee3](https://github.com/lifekit-hq/finance-sentry/commit/09afee32e1108e7327f3d1720597d36351f61e2e))

## 1.0.0 (2026-08-06)

First stable release. Finance Sentry is a personal finance aggregation platform —
an ASP.NET Core (.NET 10) modular monolith + Angular 21 SPA — that consolidates
banking, brokerage, and crypto accounts into one net-worth, spending, and research
view. All golden-path flows (login, accounts, dashboard, transactions, holdings,
budgets, subscriptions) are verified end-to-end against live data.

### Features

- **Research suite (companion data layer)**: analyst actions, valuation snapshots,
  thesis-source news (030); structured analyst data via Finnhub recommendation
  trends, retiring the Yahoo scraper (037); retrieval + RAG context layer with
  `search_research_corpus` / `get_research_context` MCP tools (036); opportunity
  scan job with machine nomination from market structure (019); MCP tool-surface
  refinement (035); guarded read-only analytics query tool (033)
- **Companion notifications**: notification modes + event-driven push (031)
- **Observability stack**: OpenTelemetry, Loki, Prometheus, Grafana dashboards,
  Hangfire-on-Postgres, job-failure Telegram alerts (023)
- **Brokerage**: IBKR holdings via tier-1 Portal session + OAuth
- **FX**: live exchange rates with daily refresh and offline fallback
- **Installments**: dedicated section with smarter detection + management
- **UI library**: new `@dsdevq-common/ui` composites — `cmn-page-header`,
  `cmn-page-container`, `cmn-tab-group`, `cmn-empty-state`, `cmn-disclosure-row`,
  `cmn-editable-field`, `cmn-list-item-row`, `cmn-select`; provider logos,
  per-asset holding icons, app version in the sidebar footer

### Bug Fixes

- **Categorization**: classify Monobank savings-jar top-ups as transfers, not
  government spend; categorize TrueLayer transactions from description text;
  case-insensitive transfer bucketing
- **TrueLayer**: self-healing reconnect, stale-sync reaper, dedup crash fix,
  rotated-refresh-token persistence, inline history-fetch + pre-expiry reminder
- **Reliability**: stop silent cron-failure loops (TrueLayer, TrendForce, Yahoo);
  treat provider 429s as transient (no false SyncFailure alerts)
- **Holdings/subscriptions**: drop zero-quantity and sold-out positions; exclude
  installments and canonicalize noisy merchant brands; USD-normalized monthly cost
- **Frontend**: green lint-build-test enforced pre-commit; alerts page no longer
  crashes on unmapped alert types; chart tooltips + URL-persisted dashboard range
- **Portfolio/quotes**: quote data-quality fixes; missing migration Designer for
  `M007_QuoteSessionMetadata`

## 0.11.0 (2026-07-09)

Baseline release — consolidation of everything built to date under a single
application version (previously the frontend and backend were versioned
independently, last tagged `frontend-v0.4.0` / backend `0.11.0`).

### Highlights

- Multi-provider aggregation: Plaid, Monobank, TrueLayer, Binance, IBKR
- Auth with email/password + Google OAuth, JWT + httpOnly refresh cookie
- Dashboard, transactions, budgets, alerts, subscription detection
- Net worth history snapshots
- Research suite: investment theses, thesis monitor, thesis track record, market structure radar, opportunity scanner, risk rules
- Read-only MCP server (`FinanceSentry.Mcp`) exposing financial data to MCP clients
- Full Docker stack + CI + automated VPS deployment
