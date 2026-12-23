using StellarDotnetSdk;
using StellarDotnetSdk.Soroban;
using StellarDotnetSdk.Operations;
using StellarDotnetSdk.Transactions;
using StellarDotnetSdk.Accounts;
using DeFindex.Sdk.Interfaces;
using DeFindex.Sdk.Services;
namespace DeFindex.Sdk.Services;

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using StellarDotnetSdk.Responses.SorobanRpc;
using System.Text.Json.Nodes;
using Newtonsoft.Json;
using Paltalabs.Defindex.Services;
using System.Numerics;

public class DefindexSdk : IDefindexSdk
{
    private readonly ScContractId _contractId;
    private readonly SorobanServer _server;

    private const int MaxSupplyReads = 5;
    private const string AmountOverTotalSupply = "Error(Contract, #124)";

    public DefindexSdk(string contractId, SorobanServer server)
    {
        _contractId = new ScContractId(contractId);
        _server = server ?? throw new ArgumentNullException(nameof(server));
    }

    public string ContractId => _contractId.InnerValue;
    public SorobanServer Server => _server;
    public DefindexHelpers Helpers = new DefindexHelpers();
    public SoroswapRouter Router = new SoroswapRouter();
    public async Task<SimulateTransactionResponse> CreateBalanceTransaction(Account account, string accountIdToCheck)
    {
        var getBalanceArgs = new SCVal[] {
            new ScAccountId(accountIdToCheck),
        };
        var balanceSymbol = new SCSymbol("balance");
        var invokeContractOperation = new InvokeContractOperation(_contractId, balanceSymbol, getBalanceArgs);

        var transaction = new TransactionBuilder(account)
            .AddOperation(invokeContractOperation)
            .Build();
        var simulatedTransaction = await this.Server.SimulateTransaction(transaction);
        if (simulatedTransaction.Error != null)
        {
            Console.WriteLine($"Error while simulating transaction: {simulatedTransaction.Error}");
            throw new Exception($"Error while simulating transaction: {simulatedTransaction.Error}");
        }
        if (simulatedTransaction.Results == null || simulatedTransaction.Results.Count() == 0)
        {
            throw new Exception("No results found in the simulated transaction.");
        }
        var xdrString = simulatedTransaction.Results[0].Xdr;
        if (string.IsNullOrEmpty(xdrString))
        {
            throw new Exception("XDR string is null or empty.");
        }
        var resultXdr = new StellarDotnetSdk.Xdr.XdrDataInputStream(Convert.FromBase64String(xdrString));
        var xdr = StellarDotnetSdk.Xdr.SCVal.Decode(resultXdr);
        var parsedResult = (SCInt128)SCInt128.FromSCValXdr(xdr);
        Console.WriteLine($"get balance transaction: {parsedResult.Lo}");

        return simulatedTransaction;
    }

    public async Task<List<ManagedFundsResult>> FetchTotalManagedFunds()
    {
        var keypair = KeyPair.Random();
        var args = new SCVal[] { };
        var symbol = new SCSymbol("fetch_total_managed_funds");
        var invokeContractOperation = new InvokeContractOperation(_contractId, symbol, args);

        var loadedAccount = new Account(keypair.AccountId, 0);
        var transaction = new TransactionBuilder(loadedAccount)
            .AddOperation(invokeContractOperation)
            .Build();

        var simulatedTransaction = await _server.SimulateTransaction(transaction);
        if (simulatedTransaction.Error != null || simulatedTransaction.Results == null || simulatedTransaction.Results.Count() == 0)
        {
            throw new Exception($"Error fetching total managed funds: {simulatedTransaction.Error}");
        }
        var parsedResult = DefindexResponseParser.ParseManagedFundsResult(simulatedTransaction);
        return parsedResult;
    }

    public bool InitializeAsync()
    {
        Console.WriteLine("Starting SDK initialization...");
        // Implementation here
        Console.WriteLine("SDK initialization completed!");
        return true;
    }

    public async Task<VaultShares> GetUserShares(string accountId)
    {
        var keypair = KeyPair.Random();
        var args = new SCVal[] {
            new ScAccountId(accountId),
        };
        var symbol = new SCSymbol("balance");
        var invokeContractOperation = new InvokeContractOperation(_contractId, symbol, args);
        var loadedAccount = new Account(keypair.AccountId, 0);
        var transaction = new TransactionBuilder(loadedAccount)
            .AddOperation(invokeContractOperation)
            .Build();

        var simulatedTransaction = await _server.SimulateTransaction(transaction);
        if (simulatedTransaction.Error != null || simulatedTransaction.Results == null || simulatedTransaction.Results.Count() == 0)
        {
            throw new Exception($"Error getting user shares: {simulatedTransaction.Error}");
        }
        var xdrString = simulatedTransaction.Results[0].Xdr;
        var resultXdr = new StellarDotnetSdk.Xdr.XdrDataInputStream(Convert.FromBase64String(xdrString!));
        var xdr = StellarDotnetSdk.Xdr.SCVal.Decode(resultXdr);
        var parsedResult = (SCInt128)SCInt128.FromSCValXdr(xdr);
        var vaultShares = new VaultShares(accountId, parsedResult.Lo);
        return vaultShares;
    }

    public async Task<ulong> GetVaultTotalShares()
    {
        //Simular llamada a la función total_supply
        var keypair = KeyPair.Random();
        var args = new SCVal[] { };
        var symbol = new SCSymbol("total_supply");
        var invokeContractOperation = new InvokeContractOperation(_contractId, symbol, args);
        var loadedAccount = new Account(keypair.AccountId, 0);
        var transaction = new TransactionBuilder(loadedAccount)
            .AddOperation(invokeContractOperation)
            .Build();

        var simulatedTransaction = await _server.SimulateTransaction(transaction);
        if (simulatedTransaction.Error != null || simulatedTransaction.Results == null || simulatedTransaction.Results.Count() == 0)
        {
            throw new Exception($"Error getting vault total shares: {simulatedTransaction.Error}");
        }
        var xdrString = simulatedTransaction.Results[0].Xdr;
        var resultXdr = new StellarDotnetSdk.Xdr.XdrDataInputStream(Convert.FromBase64String(xdrString!));
        var xdr = StellarDotnetSdk.Xdr.SCVal.Decode(resultXdr);
        var parsedResult = (SCInt128)SCInt128.FromSCValXdr(xdr);
        return parsedResult.Lo;
    }

    public async Task<Transaction> CreateDepositTransaction(
        List<ulong> amountsDesired,
        List<ulong> amountsMin,
        string from,
        bool invest)
    {
        var account = await this._server.GetAccount(from);
        var args = new SCVal[] {
            new SCVec(amountsDesired.Select(a => new SCInt128(a.ToString())).ToArray()),
            new SCVec(amountsMin.Select(a => new SCInt128(a.ToString())).ToArray()),
            new ScAccountId(from),
            new SCBool(invest),
        };
        var symbol = new SCSymbol("deposit");
        var invokeContractOperation = new InvokeContractOperation(_contractId, symbol, args);
        var transaction = new TransactionBuilder(account)
            .AddOperation(invokeContractOperation)
            .Build();
        var simulatedTransaction = await this._server.SimulateTransaction(transaction);
        if (simulatedTransaction.Error != null || simulatedTransaction.Results == null || simulatedTransaction.Results.Count() == 0)
        {
            throw new Exception($"Error creating deposit transaction: {simulatedTransaction.Error}");
        }
        return transaction;
    }

    public async Task<Transaction> CreateWithdrawTransaction(
        ulong withdrawShares,
        List<ulong> amountsMinOut,
        string from)
    {
        var account = await this._server.GetAccount(from);
        var args = new SCVal[] {
            new SCInt128(withdrawShares.ToString()),
            new SCVec(amountsMinOut.Select(a => new SCInt128(a.ToString())).ToArray()),
            new ScAccountId(from),
        };
        var symbol = new SCSymbol("withdraw");
        var invokeContractOperation = new InvokeContractOperation(_contractId, symbol, args);
        var transaction = new TransactionBuilder(account)
            .AddOperation(invokeContractOperation)
            .Build();
        var simulatedTransaction = await this._server.SimulateTransaction(transaction);
        if (simulatedTransaction.Error != null || simulatedTransaction.Results == null || simulatedTransaction.Results.Count() == 0)
        {
            throw new Exception($"Error creating withdraw transaction: {simulatedTransaction.Error}");
        }
        return transaction;
    }

    public Task<List<TransactionResult>> ParseTransactionResponse(GetTransactionResponse txResponse)
    {
        if (txResponse.Status != GetTransactionResponse.TransactionStatus.SUCCESS)
        {
            throw new Exception($"Transaction failed with status: {txResponse.Status}");
        }
        
        if (txResponse.TxHash == null)
        {
            throw new Exception("Transaction hash is null.");
        }

        // For successful Soroban transactions, we need to get the result from either ResultValue or SorobanMeta
        SCVal? result = null;
        
        if (txResponse.ResultValue != null)
        {
            result = (SCVal)SCVal.FromXdrBase64(txResponse.ResultValue.ToXdrBase64());
        }
        else
        {
            // Try to extract the result from the transaction's Soroban metadata
            // The actual return value is in the transaction meta under SorobanMeta
            // We need to parse the ResultMetaXdr to get the SorobanMeta.ReturnValue
            
            if (txResponse.ResultMetaXdr != null)
            {
                try
                {
                    // Parse the result meta XDR to extract SorobanMeta.ReturnValue
                    var resultMeta = TransactionMeta.FromXdrBase64(txResponse.ResultMetaXdr);
                    
                    // Try to access SorobanMeta through reflection or dynamic properties
                    var sorobanMetaProperty = resultMeta.GetType().GetProperty("SorobanMeta");
                    if (sorobanMetaProperty != null)
                    {
                        var sorobanMeta = sorobanMetaProperty.GetValue(resultMeta);
                        var returnValueProperty = sorobanMeta?.GetType().GetProperty("ReturnValue");
                        if (returnValueProperty != null)
                        {
                            result = (SCVal)returnValueProperty.GetValue(sorobanMeta);
                        }
                        else
                        {
                            // Fallback: return empty result for successful transaction
                            Console.WriteLine("Warning: Could not extract ReturnValue from SorobanMeta, returning empty result");
                            return Task.FromResult(new List<TransactionResult>());
                        }
                    }
                    else
                    {
                        // Fallback: return empty result for successful transaction
                        Console.WriteLine("Warning: Could not find SorobanMeta in transaction result, returning empty result");
                        return Task.FromResult(new List<TransactionResult>());
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Warning: Error parsing transaction meta: {ex.Message}, returning empty result");
                    return Task.FromResult(new List<TransactionResult>());
                }
            }
            else
            {
                // No result data available, return empty result for successful transaction
                Console.WriteLine("Warning: No result data available, returning empty result");
                return Task.FromResult(new List<TransactionResult>());
            }
        }
        
        if (result == null)
        {
            Console.WriteLine("Warning: No result value could be extracted, returning empty result");
            return Task.FromResult(new List<TransactionResult>());
        }
        
        var parsedResponse = DefindexResponseParser.ParseSubmittedTransaction(result, txResponse.TxHash);
        return Task.FromResult(parsedResponse);
    }

    public async Task<List<uint>> GetVaultFee()
    {
        var simulatedTx = await Helpers.CallContractMethod(
            this._contractId.InnerValue,
            "get_fees",
            new SCVal[] { },
            this.Server
        );
        var result = simulatedTx?.Results?.FirstOrDefault()?.Xdr;
        if (result == null)
        {
            throw new Exception("Failed to get vault fee: result is null.");
        }
        var xdrDataInputStream = new StellarDotnetSdk.Xdr.XdrDataInputStream(Convert.FromBase64String(result));
        var xdr = StellarDotnetSdk.Xdr.SCVal.Decode(xdrDataInputStream).Vec.InnerValue;
        var results = new List<uint>();
        foreach (var item in xdr)
        {
            if (item.U32 is StellarDotnetSdk.Xdr.Uint32 uint32Value)
            {
                results.Add(uint32Value.InnerValue);
            }
            else
            {
                throw new Exception($"Unexpected type in results: {item.GetType()}");
            }
        }
        return results;
    }


    public async Task<decimal?> GetVaultAPY()
    {
        try
        {
            var assetAllocation = await FetchTotalManagedFunds();
            var network = await Server.GetNetwork();
            var networkName = network.Passphrase.IndexOf("public", StringComparison.OrdinalIgnoreCase) >= 0 ? "mainnet" : "testnet";

            var defindexDeploymentsJson = await Helpers.FetchDefindexDeployments(networkName);
            var blendDeployConfig = await Helpers.FetchBlendDeployConfig();
            if (defindexDeploymentsJson is null || !defindexDeploymentsJson.ContainsKey("ids")) return null;
            var strategiesIds = Helpers.ExtractStrategyIds(assetAllocation, defindexDeploymentsJson);
            if (strategiesIds is null || !strategiesIds.Any() || blendDeployConfig is null || !strategiesIds.Any())
                return null;

            var networkConfig = Utils.GetNetworkConfig(blendDeployConfig, networkName);
            if (networkConfig == null) return null;
            var blendStrategiesArray = Utils.GetBlendStrategiesArray(networkConfig);
            if (blendStrategiesArray == null) return null;

            var blendPoolAddressesFound = Helpers.FindBlendPoolAddresses(strategiesIds, blendStrategiesArray);
            var reserves = await Router.GetPairReserves(assetAllocation[0].Asset!, Utils.BLND, Server);

            var poolConfigDict = await Utils.FetchPoolConfigs(blendPoolAddressesFound, defindexDeploymentsJson, Server);
            var reserveDataDict = await Utils.FetchReserveData(blendPoolAddressesFound, defindexDeploymentsJson, assetAllocation[0].Asset!, Server);
            var reserveEmissionsDict = await Utils.FetchReserveEmissions(blendPoolAddressesFound, defindexDeploymentsJson, reserveDataDict, Server);

            var defindexVaultFees = await GetVaultFee();
            var vaultFee = defindexVaultFees.Count > 0 ? defindexVaultFees[0] : 0;

            var apy = Utils.calculateAssetAPY(
                poolConfigDict,
                reserveEmissionsDict,
                reserveDataDict,
                assetAllocation[0],
                reserves,
                vaultFee
            );

            return apy;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in GetVaultAPY: {ex.Message}");
            return null;
        }
    }

    public async Task<List<BigInteger>> GetAssetAmountsPerShares(BigInteger vaultShares)
    {
        if (vaultShares <= 0)
        {
            throw new ArgumentException("Vault shares must be greater than zero.");
        }
        var assetAmounts = new List<BigInteger>();
        var response = await Helpers.CallContractMethod(
            this._contractId.InnerValue,
            "get_asset_amounts_per_shares",
            new SCVal[] { new SCInt128(vaultShares.ToString()) },
            this.Server
        );
        if (response?.Results == null || response.Results.Count() == 0)
        {
            throw new Exception("No results found in the response.");
        }
        var xdrString = response.Results[0].Xdr;
        if (string.IsNullOrEmpty(xdrString))
        {
            throw new Exception("XDR string is null or empty.");
        }
        var rawVec = (SCVec)StellarDotnetSdk.Soroban.SCVec.FromXdrBase64(xdrString);
        foreach (var item in rawVec.InnerValue)
        {
            if (item is SCInt128)
            {
                var bigIntValue = DefindexResponseParser.ToBigInteger((SCInt128)item);
                assetAmounts.Add(bigIntValue);
            }
        }
        return assetAmounts;
    }

    /// <summary>
    /// Shares to burn to withdraw at least <paramref name="assetAmount"/> of the vault's first asset.
    /// </summary>
    public async Task<BigInteger> FromAssetToShares(
        BigInteger assetAmount
        )
    {
        var (totalShares, managedAmount) = await ReadSupplyAndFunds();
        if (managedAmount <= 0)
        {
            throw new InvalidOperationException("The vault holds no funds.");
        }
        // Rounded up: withdraw rounds down, so rounding down here would pay less than requested.
        return (assetAmount * totalShares + managedAmount - 1) / managedAmount;
    }

    /// <summary>
    /// Valuing the whole supply gives the vault's funds net of fees, as withdraw computes them.
    /// </summary>
    private async Task<(BigInteger TotalShares, BigInteger ManagedAmount)> ReadSupplyAndFunds()
    {
        for (var attempt = 1; ; attempt++)
        {
            var totalShares = await ReadInt128("total_supply");
            if (totalShares <= 0)
            {
                throw new InvalidOperationException("The vault has no shares.");
            }
            try
            {
                return (totalShares, (await GetAssetAmountsPerShares(totalShares))[0]);
            }
            catch (Exception e) when (attempt < MaxSupplyReads && e.Message.Contains(AmountOverTotalSupply))
            {
                // Someone withdrew between the two reads, so the supply is now smaller: read it again.
            }
        }
    }

    public async Task<Transaction> CreateWithdrawUnderlyingTx(
        BigInteger withdrawAmount,
        int toleranceBPS,
        string from
    )
    {
        if (withdrawAmount <= 0)
        {
            throw new ArgumentException("Withdraw amount must be greater than zero.");
        }
        if (toleranceBPS < 0 || toleranceBPS > 10000)
        {
            throw new ArgumentOutOfRangeException("Tolerance BPS must be between 0 and 10000.");
        }
        BigInteger amountToShares = await FromAssetToShares(withdrawAmount);
        var amountWithTolerance = withdrawAmount * (10000 - toleranceBPS) / 10000;
        var minAmountsOut = new List<ulong> { DefindexResponseParser.BigIntegerToUlongSafe(amountWithTolerance) };
        var withdrawShares = DefindexResponseParser.BigIntegerToUlongSafe(amountToShares);
        var transaction = await CreateWithdrawTransaction(
            withdrawShares,
            minAmountsOut,
            from
        );
        return transaction;
    }

    public async Task<Transaction> CreateMigrateTransaction(
        string toVault,
        string from,
        int slippageBps = VaultMigration.DefaultSlippageBps)
    {
        if (!StrKey.IsValidEd25519PublicKey(from))
        {
            throw new ArgumentException("Only Stellar accounts (G...) can migrate.", nameof(from));
        }
        if (!StrKey.IsValidContractId(toVault) || toVault == ContractId)
        {
            throw new ArgumentException("The target must be a vault contract (C...) other than the source vault.", nameof(toVault));
        }
        VaultMigration.EnsureValidSlippage(slippageBps);

        var operation = await BuildMigrateOperation(toVault, from, slippageBps);
        var account = await _server.GetAccount(from);
        var transaction = new TransactionBuilder(account)
            .AddOperation(operation)
            .Build();
        var simulatedTransaction = await _server.SimulateTransaction(transaction);
        if (simulatedTransaction.Error != null || simulatedTransaction.Results == null || simulatedTransaction.Results.Length == 0)
        {
            throw new Exception($"Error creating migrate transaction: {simulatedTransaction.Error}");
        }
        return transaction;
    }

    internal async Task<InvokeContractOperation> BuildMigrateOperation(string toVault, string from, int slippageBps)
    {
        var network = _server.GetNetwork();
        var userShares = ReadInt128("balance", new ScAccountId(from));
        var fromAssets = GetVaultAssets(ContractId);
        var toAssets = GetVaultAssets(toVault);
        await Task.WhenAll(network, userShares, fromAssets, toAssets);

        VaultMigration.EnsureSameAssets(fromAssets.Result, toAssets.Result);
        var shares = userShares.Result;
        if (shares <= 0)
        {
            throw new InvalidOperationException($"{from} holds no shares in {ContractId}.");
        }

        var amounts = VaultMigration.ApplySlippage(await GetAssetAmountsPerShares(shares), slippageBps);
        if (amounts.Any(amount => amount <= 0))
        {
            throw new InvalidOperationException("The position is too small to migrate: it rounds to zero after slippage.");
        }

        var invocations = VaultMigration.BuildInvocations(ContractId, toVault, from, shares, amounts);
        return StellarRouter.BuildExec(StellarRouter.AddressFor(network.Result.Passphrase), from, invocations);
    }

    private async Task<BigInteger> ReadInt128(string method, params SCVal[] args) =>
        DefindexResponseParser.ToBigInteger((SCInt128)await ReadContract(ContractId, method, args));

    private async Task<List<string>> GetVaultAssets(string vault)
    {
        var assets = (SCVec)await ReadContract(vault, "get_assets");
        return assets.InnerValue
            .Select(asset => ((SCMap)asset).Entries.Single(entry => entry.Key is SCSymbol { InnerValue: "address" }))
            .Select(entry => ((ScContractId)entry.Value).InnerValue)
            .ToList();
    }

    private async Task<SCVal> ReadContract(string contract, string method, params SCVal[] args)
    {
        var response = await Helpers.CallContractMethod(contract, method, args, _server);
        var xdr = response?.Results?.FirstOrDefault()?.Xdr
            ?? throw new Exception($"{method} on {contract} returned no value.");
        return SCVal.FromXdrBase64(xdr);
    }
}