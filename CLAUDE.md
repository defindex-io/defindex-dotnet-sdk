# DeFindex.Sdk (.NET)

NuGet package `DeFindex.Sdk`: reads DeFindex vaults and builds unsigned vault transactions.

- **Talks to Stellar RPC directly**, never to the DeFindex API, so it needs no API key. Where the
  API builds the same transaction (migration, withdraw by amount), keep the two in step.
- **Transactions come back unsigned and without their resource data.** Callers simulate, set the
  Soroban data, sign and submit, as in the README. Every `Create*` method follows this.

## Commands

- `dotnet build` also packs `bin/Debug/DeFindex.Sdk.<version>.nupkg`.
- `dotnet test --filter "Category!=Integration&Category!=Performance"` runs offline.
- `dotnet test` also runs the testnet suites, which fund accounts and submit transactions.
- With only a newer .NET runtime installed, set `DOTNET_ROLL_FORWARD=LatestMajor`.

## Gotchas

- `tests/` compiles into the package assembly, so tests see `internal` members, and the test
  frameworks are dependencies of the published package.
- **Migration deposits a floor of the withdrawn amount.** The same number is withdraw's minimum and
  deposit's amount, so the deposit never takes extra funds from the wallet. The rest stays there.
- **`FromAssetToShares` values the whole supply**, not a fixed number of shares: the contract rejects
  share amounts above the supply, and this keeps full precision. It rounds up because withdraw rounds down.
- `GetUserShares` and `GetVaultTotalShares` keep only the low 64 bits of an i128. New code should use
  `ReadInt128`.
- `GetVaultAPY` understands only Blend strategies and reads its config from the archived
  `paltalabs/defindex` repository.
- `SorobanServer` is deprecated in stellar-dotnet-sdk but is part of the public API here; replacing it
  with `StellarRpcServer` is a breaking change.
- Testnet resets wipe the vaults the tests use. Set `TEST_VAULT_ADDRESS` and `TEST_TARGET_VAULT_ADDRESS`
  to two vaults that hold the same asset.
