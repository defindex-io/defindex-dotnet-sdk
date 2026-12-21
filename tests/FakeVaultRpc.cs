using System.Net;
using System.Numerics;
using System.Text;
using System.Text.Json;
using StellarDotnetSdk;
using StellarDotnetSdk.Operations;
using StellarDotnetSdk.Soroban;
using StellarDotnetSdk.Transactions;

namespace DeFindex.Sdk.Tests;

/// <summary>Thrown by a reply to make the simulation fail with this error.</summary>
internal sealed class ContractCallException(string message) : Exception(message);

/// <summary>
/// Answers getNetwork and simulateTransaction in memory. Each simulated call is resolved by
/// contract and function name, so tests state only the vault reads they depend on.
/// </summary>
internal sealed class FakeVaultRpc : HttpMessageHandler
{
    private readonly Dictionary<(string Contract, string Function), Func<SCVal[], SCVal>> _calls = new();

    public string Passphrase { get; init; } = Network.TestnetPassphrase;

    public FakeVaultRpc On(string contract, string function, Func<SCVal[], SCVal> reply)
    {
        _calls[(contract, function)] = reply;
        return this;
    }

    /// <summary>A vault holding <paramref name="managed"/> of each asset against <paramref name="supply"/> shares.</summary>
    public FakeVaultRpc WithVault(string vault, string[] assets, BigInteger supply, BigInteger[] managed, BigInteger balance)
    {
        On(vault, "balance", _ => Int128(balance));
        On(vault, "total_supply", _ => Int128(supply));
        On(vault, "get_assets", _ => new SCVec(assets.Select(Asset).ToArray()));
        On(vault, "get_asset_amounts_per_shares", args =>
        {
            var shares = DefindexResponseParser.ToBigInteger((SCInt128)args[0]);
            return new SCVec(managed.Select(total => (SCVal)Int128(total * shares / supply)).ToArray());
        });
        return this;
    }

    public SorobanServer CreateServer() => new("https://rpc.invalid", new HttpClient(this));

    public static SCInt128 Int128(BigInteger value) => new(value.ToString());

    private static SCVal Asset(string address) => new SCMap(new[]
    {
        new SCMapEntry(new SCSymbol("address"), new ScContractId(address)),
        new SCMapEntry(new SCSymbol("strategies"), new SCVec(Array.Empty<SCVal>())),
    });

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        var method = body.RootElement.GetProperty("method").GetString();
        object result = method switch
        {
            "getNetwork" => new { passphrase = Passphrase, protocolVersion = 30 },
            "simulateTransaction" => Simulate(body.RootElement.GetProperty("params").GetProperty("transaction").GetString()!),
            _ => throw new InvalidOperationException($"Unexpected RPC method {method}"),
        };
        var json = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = body.RootElement.GetProperty("id").ToString(), result });
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    private object Simulate(string envelope)
    {
        var call = ((InvokeContractOperation)Transaction.FromEnvelopeXdr(envelope).Operations[0]).HostFunction;
        var contract = ((ScContractId)call.ContractAddress).InnerValue;
        if (!_calls.TryGetValue((contract, call.FunctionName.InnerValue), out var reply))
        {
            return new { latestLedger = 1, error = $"No reply for {call.FunctionName.InnerValue} on {contract}" };
        }
        try
        {
            return new { latestLedger = 1, results = new[] { new { auth = Array.Empty<string>(), xdr = reply(call.Args).ToXdrBase64() } } };
        }
        catch (ContractCallException e)
        {
            return new { latestLedger = 1, error = e.Message };
        }
    }
}
