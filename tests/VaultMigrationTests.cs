using System.Numerics;
using DeFindex.Sdk.Services;
using StellarDotnetSdk;
using StellarDotnetSdk.Accounts;
using StellarDotnetSdk.Operations;
using StellarDotnetSdk.Soroban;
using Xunit;

namespace DeFindex.Sdk.Tests;

public class VaultMigrationTests
{
    private const string FromVault = "CCLV4H7WTLJQ7ATLHBBQV2WW3OINF3FOY5XZ7VPHZO7NH3D2ZS4GFSF6";
    private const string ToVault = "CA5JMM63NXRPARRAIM5KBJ6F2P46QMPBUFTBYTQJRMOIFLIT53QXUR3D";
    private const string AssetA = "CDLZFC3SYJYDZT7K67VZ75HPJVIEUVNIXF47ZG2FB2RMQQVU2HHGCYSC";
    private const string AssetB = "CCW67TSZV3SSS2HXMBQ5JFGCKJNXKZM7UQUWUZPUTHXSTZLEO7SJMI75";
    private const string MainnetRouter = "CDAW42JDSDEI2DXEPP4E7OAYNCRUA4LGCZHXCJ4BV5WVI4O4P77FO4UV";
    private const string TestnetRouter = "CAG7OQAN4YO65ZLOYA5PWJKPYYE5BVH7QSRI4KAW7VBMIH6N6LG5ECSL";

    private static readonly string User = KeyPair.Random().AccountId;

    private static FakeVaultRpc Rpc(BigInteger balance, string[]? toAssets = null, string? passphrase = null) =>
        new FakeVaultRpc { Passphrase = passphrase ?? Network.TestnetPassphrase }
            .WithVault(FromVault, new[] { AssetA }, 1_000_000, new BigInteger[] { 1_092_000 }, balance)
            .WithVault(ToVault, toAssets ?? new[] { AssetA }, 1_000_000, new BigInteger[] { 1_000_000 }, 0);

    private static DefindexSdk Sdk(FakeVaultRpc rpc) => new(FromVault, rpc.CreateServer());

    [Fact]
    public async Task Migration_WithdrawsEveryShareAndDepositsTheFloor()
    {
        var call = (await Sdk(Rpc(balance: 500_000)).BuildMigrateOperation(ToVault, User, 10)).HostFunction;

        Assert.Equal(TestnetRouter, ((ScContractId)call.ContractAddress).InnerValue);
        Assert.Equal("exec", call.FunctionName.InnerValue);
        Assert.Equal(User, ((ScAccountId)call.Args[0]).InnerValue);

        var invocations = ((SCVec)call.Args[1]).InnerValue;
        Assert.Equal(2, invocations.Length);

        // 500000 shares are worth 546000; minus 10 bps that is 545454.
        var withdraw = Invocation(invocations[0], FromVault, "withdraw");
        Assert.Equal(500_000, Value(withdraw[0]));
        Assert.Equal(new BigInteger[] { 545_454 }, Values(withdraw[1]));
        Assert.Equal(User, ((ScAccountId)withdraw[2]).InnerValue);

        var deposit = Invocation(invocations[1], ToVault, "deposit");
        Assert.Equal(new BigInteger[] { 545_454 }, Values(deposit[0]));
        Assert.Equal(new BigInteger[] { 545_454 }, Values(deposit[1]));
        Assert.Equal(User, ((ScAccountId)deposit[2]).InnerValue);
        Assert.True(((SCBool)deposit[3]).InnerValue);
    }

    [Fact]
    public async Task Migration_KeepsAmountsAboveUInt64()
    {
        var supply = BigInteger.Pow(10, 24);
        var rpc = new FakeVaultRpc()
            .WithVault(FromVault, new[] { AssetA }, supply, new[] { supply }, supply)
            .WithVault(ToVault, new[] { AssetA }, 1, new BigInteger[] { 1 }, 0);

        var call = (await Sdk(rpc).BuildMigrateOperation(ToVault, User, 0)).HostFunction;

        var withdraw = Invocation(((SCVec)call.Args[1]).InnerValue[0], FromVault, "withdraw");
        Assert.Equal(supply, Value(withdraw[0]));
        Assert.Equal(new[] { supply }, Values(withdraw[1]));
    }

    [Fact]
    public async Task Migration_UsesTheMainnetRouterOnMainnet()
    {
        var operation = await Sdk(Rpc(500_000, passphrase: Network.PublicPassphrase)).BuildMigrateOperation(ToVault, User, 10);

        Assert.Equal(MainnetRouter, ((ScContractId)operation.HostFunction.ContractAddress).InnerValue);
    }

    [Fact]
    public async Task Migration_RejectsAnUnknownNetwork() =>
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            Sdk(Rpc(500_000, passphrase: "Some private network")).BuildMigrateOperation(ToVault, User, 10));

    [Fact]
    public async Task Migration_RejectsAUserWithoutShares() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => Sdk(Rpc(0)).BuildMigrateOperation(ToVault, User, 10));

    [Fact]
    public async Task Migration_RejectsAPositionThatRoundsToZero() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => Sdk(Rpc(1)).BuildMigrateOperation(ToVault, User, 10));

    public static TheoryData<string[]> IncompatibleAssets => new()
    {
        new[] { AssetB },
        new[] { AssetA, AssetB },
        Array.Empty<string>(),
    };

    [Theory]
    [MemberData(nameof(IncompatibleAssets))]
    public async Task Migration_RejectsVaultsWithDifferentAssets(string[] toAssets) =>
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Sdk(Rpc(500_000, toAssets)).BuildMigrateOperation(ToVault, User, 10));

    [Fact]
    public async Task Migration_RejectsTheSameAssetsInAnotherOrder()
    {
        var managed = new BigInteger[] { 10_000, 10_000 };
        var rpc = new FakeVaultRpc()
            .WithVault(FromVault, new[] { AssetA, AssetB }, 10_000, managed, 5_000)
            .WithVault(ToVault, new[] { AssetB, AssetA }, 10_000, managed, 0);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Sdk(rpc).BuildMigrateOperation(ToVault, User, 10));
    }

    [Theory]
    [InlineData(FromVault)]
    [InlineData("")]
    [InlineData("INVALID_ADDRESS")]
    public async Task Migration_RejectsAnInvalidTargetVault(string toVault) =>
        await Assert.ThrowsAsync<ArgumentException>(() => Sdk(Rpc(500_000)).CreateMigrateTransaction(toVault, User));

    [Theory]
    [InlineData("")]
    [InlineData("INVALID_ADDRESS")]
    [InlineData(ToVault)]
    public async Task Migration_RejectsAnythingButAGAddress(string from) =>
        await Assert.ThrowsAsync<ArgumentException>(() => Sdk(Rpc(500_000)).CreateMigrateTransaction(ToVault, from));

    [Theory]
    [InlineData(-1)]
    [InlineData(10_001)]
    public async Task Migration_RejectsSlippageOutOfRange(int slippageBps) =>
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            Sdk(Rpc(500_000)).CreateMigrateTransaction(ToVault, User, slippageBps));

    [Fact]
    public void ParseSubmittedTransaction_ReturnsBothLegsOfAMigration()
    {
        var withdrawn = new SCVec(new SCVal[] { FakeVaultRpc.Int128(546_000) });
        var deposited = new SCVec(new SCVal[]
        {
            new SCVec(new SCVal[] { FakeVaultRpc.Int128(545_454) }),
            FakeVaultRpc.Int128(545_000),
            new SCVoid(),
        });

        var results = DefindexResponseParser.ParseSubmittedTransaction(new SCVec(new SCVal[] { withdrawn, deposited }), "hash");

        Assert.Equal(2, results.Count);
        Assert.Equal(new BigInteger[] { 546_000 }, results[0].Amounts);
        Assert.Equal(new BigInteger[] { 545_454 }, results[1].Amounts);
        Assert.Equal(545_000, results[1].SharesChanged);
        Assert.All(results, result => Assert.Equal("hash", result.TransactionHash));
    }

    [Fact]
    public void ParseSubmittedTransaction_KeepsEveryAssetOfAMigration()
    {
        var amounts = new SCVec(new SCVal[] { FakeVaultRpc.Int128(10), FakeVaultRpc.Int128(20) });
        var deposited = new SCVec(new SCVal[] { amounts, FakeVaultRpc.Int128(30), new SCVoid() });

        var results = DefindexResponseParser.ParseSubmittedTransaction(new SCVec(new SCVal[] { amounts, deposited }), "hash");

        Assert.Equal(2, results.Count);
        Assert.All(results, result => Assert.Equal(new BigInteger[] { 10, 20 }, result.Amounts));
    }

    [Fact]
    public void ParseSubmittedTransaction_StillParsesASingleWithdrawal()
    {
        var results = DefindexResponseParser.ParseSubmittedTransaction(new SCVec(new SCVal[] { FakeVaultRpc.Int128(42) }), "hash");

        var result = Assert.Single(results);
        Assert.Equal(new BigInteger[] { 42 }, result.Amounts);
        Assert.Equal(42, result.SharesChanged);
    }

    private static SCVal[] Invocation(SCVal invocation, string contract, string method)
    {
        var parts = ((SCVec)invocation).InnerValue;
        Assert.Equal(4, parts.Length);
        Assert.Equal(contract, ((ScContractId)parts[0]).InnerValue);
        Assert.Equal(method, ((SCSymbol)parts[1]).InnerValue);
        Assert.False(((SCBool)parts[3]).InnerValue);
        return ((SCVec)parts[2]).InnerValue;
    }

    private static BigInteger Value(SCVal value) => DefindexResponseParser.ToBigInteger((SCInt128)value);

    private static BigInteger[] Values(SCVal vec) => ((SCVec)vec).InnerValue.Select(Value).ToArray();
}
