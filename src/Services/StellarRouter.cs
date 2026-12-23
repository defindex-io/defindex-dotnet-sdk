using StellarDotnetSdk;
using StellarDotnetSdk.Operations;
using StellarDotnetSdk.Soroban;

namespace DeFindex.Sdk.Services;

/// <summary>One contract call inside a Stellar Router batch.</summary>
internal sealed record RouterInvocation(string Contract, string Method, SCVal[] Args);

/// <summary>
/// The Stellar Router runs several contract calls in one transaction. Every call here is
/// sent with can_fail = false, so either all of them succeed or the transaction reverts.
/// </summary>
internal static class StellarRouter
{
    private const string MainnetAddress = "CDAW42JDSDEI2DXEPP4E7OAYNCRUA4LGCZHXCJ4BV5WVI4O4P77FO4UV";
    private const string TestnetAddress = "CAG7OQAN4YO65ZLOYA5PWJKPYYE5BVH7QSRI4KAW7VBMIH6N6LG5ECSL";

    public static string AddressFor(string networkPassphrase) => networkPassphrase switch
    {
        Network.PublicPassphrase => MainnetAddress,
        Network.TestnetPassphrase => TestnetAddress,
        _ => throw new NotSupportedException($"No Stellar Router is known for network '{networkPassphrase}'."),
    };

    public static InvokeContractOperation BuildExec(string routerAddress, string caller, IEnumerable<RouterInvocation> invocations)
    {
        var args = new SCVal[]
        {
            new ScAccountId(caller),
            new SCVec(invocations.Select(ToScVal).ToArray()),
        };
        return new InvokeContractOperation(new ScContractId(routerAddress), new SCSymbol("exec"), args);
    }

    private static SCVal ToScVal(RouterInvocation invocation) => new SCVec(new SCVal[]
    {
        new ScContractId(invocation.Contract),
        new SCSymbol(invocation.Method),
        new SCVec(invocation.Args),
        new SCBool(false),
    });
}
