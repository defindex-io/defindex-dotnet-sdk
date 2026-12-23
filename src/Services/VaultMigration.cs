using System.Numerics;
using StellarDotnetSdk.Soroban;

namespace DeFindex.Sdk.Services;

/// <summary>Rules for moving a position between two vaults, kept in step with the DeFindex API.</summary>
internal static class VaultMigration
{
    public const int DefaultSlippageBps = 10;
    private const int MaxBps = 10_000;

    public static void EnsureValidSlippage(int slippageBps)
    {
        if (slippageBps < 0 || slippageBps > MaxBps)
        {
            throw new ArgumentOutOfRangeException(nameof(slippageBps), slippageBps, $"Slippage must be between 0 and {MaxBps} basis points.");
        }
    }

    public static List<BigInteger> ApplySlippage(IEnumerable<BigInteger> amounts, int slippageBps) =>
        amounts.Select(amount => amount * (MaxBps - slippageBps) / MaxBps).ToList();

    /// <summary>
    /// deposit matches amounts to assets by position, so the same assets in another order
    /// would deposit against the wrong one.
    /// </summary>
    public static void EnsureSameAssets(List<string> fromAssets, List<string> toAssets)
    {
        if (fromAssets.Count == 0 || !fromAssets.SequenceEqual(toAssets))
        {
            throw new InvalidOperationException(
                $"Both vaults must hold the same assets in the same order: source holds [{string.Join(", ", fromAssets)}], target holds [{string.Join(", ", toAssets)}].");
        }
    }

    /// <summary>
    /// <paramref name="amounts"/> is both the least the withdrawal must pay and what the deposit
    /// takes, so the deposit never pulls extra funds from the user's wallet.
    /// </summary>
    public static RouterInvocation[] BuildInvocations(string fromVault, string toVault, string user, BigInteger shares, List<BigInteger> amounts) => new[]
    {
        new RouterInvocation(fromVault, "withdraw", new SCVal[]
        {
            ToInt128(shares), ToInt128Vec(amounts), new ScAccountId(user),
        }),
        new RouterInvocation(toVault, "deposit", new SCVal[]
        {
            ToInt128Vec(amounts), ToInt128Vec(amounts), new ScAccountId(user), new SCBool(true),
        }),
    };

    private static SCInt128 ToInt128(BigInteger value) => new(value.ToString());

    private static SCVec ToInt128Vec(IEnumerable<BigInteger> values) =>
        new(values.Select(value => (SCVal)ToInt128(value)).ToArray());
}
