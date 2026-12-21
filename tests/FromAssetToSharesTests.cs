using System.Numerics;
using DeFindex.Sdk.Services;
using StellarDotnetSdk.Soroban;
using Xunit;

namespace DeFindex.Sdk.Tests;

public class FromAssetToSharesTests
{
    private const string Vault = "CCLV4H7WTLJQ7ATLHBBQV2WW3OINF3FOY5XZ7VPHZO7NH3D2ZS4GFSF6";
    private const string Asset = "CDLZFC3SYJYDZT7K67VZ75HPJVIEUVNIXF47ZG2FB2RMQQVU2HHGCYSC";

    private static DefindexSdk Sdk(BigInteger supply, BigInteger managed) =>
        new(Vault, new FakeVaultRpc().WithVault(Vault, new[] { Asset }, supply, new[] { managed }, supply).CreateServer());

    [Theory]
    [InlineData(1_000_000, 1_000_000, 100_000, 100_000)] // one share is worth one unit
    [InlineData(1_000_000, 1_250_000, 100_000, 80_000)]  // shares are worth more, so fewer are burned
    [InlineData(1_000_000, 800_000, 100_000, 125_000)]   // shares lost value, so more are burned
    [InlineData(1_000_000, 1_092_036, 100, 92)]          // 91.57 rounds up, to cover the amount asked for
    [InlineData(1_000, 1_092, 1_092, 1_000)]             // everything in a small vault burns exactly the supply
    public async Task ConvertsAnAmountToTheSharesThatPayIt(long supply, long managed, long amount, long expectedShares) =>
        Assert.Equal(expectedShares, await Sdk(supply, managed).FromAssetToShares(amount));

    [Fact]
    public async Task ReadsTheSupplyAgainWhenSomeoneWithdrawsInBetween()
    {
        var supplies = new Queue<int>(new[] { 1_000_000, 900_000 });
        var rpc = new FakeVaultRpc()
            .On(Vault, "total_supply", _ => FakeVaultRpc.Int128(supplies.Dequeue()))
            .On(Vault, "get_asset_amounts_per_shares", args =>
            {
                var shares = DefindexResponseParser.ToBigInteger((SCInt128)args[0]);
                if (shares > 900_000) throw new ContractCallException("HostError: Error(Contract, #124)");
                return new SCVec(new SCVal[] { FakeVaultRpc.Int128(shares * 5 / 4) });
            });

        Assert.Equal(80_000, await new DefindexSdk(Vault, rpc.CreateServer()).FromAssetToShares(100_000));
    }

    [Fact]
    public async Task RejectsAnEmptyVault()
    {
        var rpc = new FakeVaultRpc().On(Vault, "total_supply", _ => FakeVaultRpc.Int128(0));

        await Assert.ThrowsAsync<InvalidOperationException>(() => new DefindexSdk(Vault, rpc.CreateServer()).FromAssetToShares(1));
    }
}
