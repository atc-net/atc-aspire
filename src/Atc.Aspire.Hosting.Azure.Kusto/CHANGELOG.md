# Changelog

## [1.6.1](https://github.com/atc-net/atc-aspire/compare/Atc.Aspire.Hosting.Azure.Kusto@v1.6.0...Atc.Aspire.Hosting.Azure.Kusto@v1.6.1) (2026-12-23)


### Upgrades

* **deps:** pin YamlDotNet 18.1.2 ([f1c0b33](https://github.com/atc-net/atc-aspire/commit/f1c0b339bedbc251911fbefb438c39ffe47b24cf))

## [1.6.0](https://github.com/atc-net/atc-aspire/compare/Atc.Aspire.Hosting.Azure.Kusto@v1.5.2...Atc.Aspire.Hosting.Azure.Kusto@v1.6.0) (2026-12-19)


### New features

* **kusto-hosting:** add WithCreationScripts to run several commands when a database is created ([62851a8](https://github.com/atc-net/atc-aspire/commit/62851a86bdb4c5f466ab75dd655868eb5b4d5b1c))
* **kusto-hosting:** warn when the creation script of a kept database has changed ([fe75533](https://github.com/atc-net/atc-aspire/commit/fe75533da503d788b04962df45075fe48ad49195))


### Bug fixes

* **kusto-hosting:** connect the health checks and database creation to 127.0.0.1, so the emulator turns healthy on Linux ([4a34023](https://github.com/atc-net/atc-aspire/commit/4a34023ba35c6e2ee4a7057f5565e75aa07e6fa3))
* **kusto-hosting:** keep the databases in the data volume and attach them when the container is recreated ([585b626](https://github.com/atc-net/atc-aspire/commit/585b626da7eeae15e493216ff98198a18331538b))
* **kusto-hosting:** log expected health check failures without their stack traces ([de5f889](https://github.com/atc-net/atc-aspire/commit/de5f889d4498ef03ba697d9a47bb2e0c1a50c980))
* **kusto-hosting:** reject an empty creation script ([e1479c3](https://github.com/atc-net/atc-aspire/commit/e1479c3ac4c4175275d05760949f78377b292b6b))
* **kusto-hosting:** remove the dashboard command that opens the web explorer ([67c05d9](https://github.com/atc-net/atc-aspire/commit/67c05d9b85daa1076e5a3a303fefd60c6cccaddf))
* **kusto-hosting:** report a database healthy only after its creation script has completed ([0b2b01e](https://github.com/atc-net/atc-aspire/commit/0b2b01ea7b414e555c634fe88e9dd44046bf96e1))
* **kusto-hosting:** report the emulator healthy only once its default database answers queries ([5c0561c](https://github.com/atc-net/atc-aspire/commit/5c0561c97428b0fff28a24d30fd9c4311c888cfa))
* **kusto-hosting:** update Microsoft.Azure.Kusto.Data to 14.2.4 and pin Microsoft.Bcl.Cryptography 10.0.16 ([9316cb7](https://github.com/atc-net/atc-aspire/commit/9316cb7c6cf0b61c89d715d4acd17d36233ab184))

## [1.5.2](https://github.com/atc-net/atc-aspire/compare/Atc.Aspire.Hosting.Azure.Kusto@v1.5.1...Atc.Aspire.Hosting.Azure.Kusto@v1.5.2) (2026-12-08)


### Upgrades

* **deps:** upgrade Aspire to 13.6.5 ([bd2bc21](https://github.com/atc-net/atc-aspire/commit/bd2bc217620145db9a549538d59cc3858f52761a))


### Bug fixes

* **kusto-hosting:** update the default Kusto emulator image to 2026.12.08.0745-2649-8492a0d-master ([df222a2](https://github.com/atc-net/atc-aspire/commit/df222a28d09fbc6183f6bca46a1cce8326d673f5))

## [1.5.1](https://github.com/atc-net/atc-aspire/compare/Atc.Aspire.Hosting.Azure.Kusto@v1.5.0...Atc.Aspire.Hosting.Azure.Kusto@v1.5.1) (2026-11-02)


### Upgrades

* **deps:** upgrade Aspire to 13.6.4 and the test packages ([6db3bd9](https://github.com/atc-net/atc-aspire/commit/6db3bd90a4a2327beaff533d322d23dce301f250))

## [1.5.0](https://github.com/atc-net/atc-aspire/compare/Atc.Aspire.Hosting.Azure.Kusto@v1.4.0...Atc.Aspire.Hosting.Azure.Kusto@v1.5.0) (2026-09-03)


### New features

* **hosting:** add Kusto database resources, creation scripts, two-tier health checks, resilience and dashboard commands ([f62df60](https://github.com/atc-net/atc-aspire/commit/f62df6015c4ba63ed7cb1aa8c52785eda771c212))

## [1.4.0](https://github.com/atc-net/atc-aspire/compare/Atc.Aspire.Hosting.Azure.Kusto@v1.3.0...Atc.Aspire.Hosting.Azure.Kusto@v1.4.0) (2025-08-13)


### New features

* migration from manual eventing to lifecycle event ([906e865](https://github.com/atc-net/atc-aspire/commit/906e86531b982d4e91caa2e0fec0b3b1a1bb1810))
* update aspire to version 9.4 ([d5989fc](https://github.com/atc-net/atc-aspire/commit/d5989fc8e9ed0ebb47c0409ec96dbfc05bbca1d5))

## [1.3.0](https://github.com/atc-net/atc-aspire/compare/Atc.Aspire.Hosting.Azure.Kusto@v1.2.0...Atc.Aspire.Hosting.Azure.Kusto@v1.3.0) (2025-02-26)


### New features

* upgrade aspire to v 9.1.0 and nuget packages ([d68bd5d](https://github.com/atc-net/atc-aspire/commit/d68bd5d37ef306846c505d3f0a86eec305a77d11))

## [1.2.0](https://github.com/atc-net/atc-aspire/compare/Atc.Aspire.Hosting.Azure.Kusto@v1.1.0...Atc.Aspire.Hosting.Azure.Kusto@v1.2.0) (2025-02-06)


### New features

* update documentation for each package ([efb9a70](https://github.com/atc-net/atc-aspire/commit/efb9a7049d5ae27b3331d5ae215811be6f7e9605))

## [1.1.0](https://github.com/atc-net/atc-aspire/compare/Atc.Aspire.Hosting.Azure.Kusto-v1.0.0...Atc.Aspire.Hosting.Azure.Kusto@v1.1.0) (2025-02-06)


### New features

* add initial packages Atc.Aspire.Azure.Kusto and Atc.Aspire.Hosting.Azure.Kusto ([90e768f](https://github.com/atc-net/atc-aspire/commit/90e768f6f9ca8da748d82e4069e1bbe369310e3b))
