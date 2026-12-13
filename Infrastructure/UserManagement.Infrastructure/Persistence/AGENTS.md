# FileDb instructions

Apply the [repository instructions](../../../AGENTS.md) to work affecting the CSV persistence contract, including its callers and the startup seeder.

- **FILEDB-01** Route reads and writes through the existing `IFileDbContext` and serializers. Keep credential and profile mutations within the existing write lock. Trace audit writes separately and check the effect of cancellation or failure between file operations. The lock coordinates access within one process.
- **FILEDB-02** Treat CSV headers, column order, delimiters, encoding, identifier joins and audit snapshot formats as persisted contracts. Read representative existing records and verify round trips with synthetic copies when changing serialization. Obtain approval for an incompatible format change and address existing data explicitly.
- **FILEDB-03** Use disposable, synthetic data for verification. Check the effective paths before any run that can create, seed or modify files. The [test factory](../../../Tests/UserManager.Tests.Integration/Infrastructore/CustomWebApplicationFactory.cs) supplies separate test paths. Preserve existing data when changing the startup seeder.
