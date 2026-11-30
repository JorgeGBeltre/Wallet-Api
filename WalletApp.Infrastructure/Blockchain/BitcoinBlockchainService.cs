using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using NBitcoin;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.Blockchain
{
    public class BitcoinBlockchainService : IBitcoinBlockchainService
    {
        private readonly HttpClient _httpClient;
        private readonly BlockchainOptions _options;

        public BitcoinBlockchainService(HttpClient httpClient, IOptions<BlockchainOptions> options)
        {
            _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            _options = options?.Value ?? throw new ArgumentNullException(nameof(options));

            var rpcUrl = _options.Bitcoin.RpcUrl;
            if (!string.IsNullOrWhiteSpace(rpcUrl))
            {
                // Ensure it ends with slash so relative URIs work correctly
                if (!rpcUrl.EndsWith("/"))
                {
                    rpcUrl += "/";
                }
                _httpClient.BaseAddress = new Uri(rpcUrl);
            }
        }

        private Network GetNBitcoinNetwork()
        {
            var netName = _options.Bitcoin.Network;
            if (string.IsNullOrWhiteSpace(netName))
            {
                return Network.TestNet;
            }

            if (netName.Equals("Mainnet", StringComparison.OrdinalIgnoreCase) ||
                netName.Equals("Main", StringComparison.OrdinalIgnoreCase) ||
                netName.Equals("MainNet", StringComparison.OrdinalIgnoreCase))
            {
                return Network.Main;
            }

            return Network.TestNet;
        }

        public async Task<decimal> GetBalanceAsync(string publicKey)
        {
            if (string.IsNullOrWhiteSpace(publicKey))
                throw new ArgumentNullException(nameof(publicKey));

            var network = GetNBitcoinNetwork();
            // Validate address format
            try
            {
                BitcoinAddress.Create(publicKey, network);
            }
            catch (Exception ex)
            {
                throw new ArgumentException($"Invalid Bitcoin public address for the configured network ({network}): {ex.Message}", nameof(publicKey));
            }

            var response = await _httpClient.GetAsync($"address/{publicKey}/utxo");
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    return 0m;
                }
                throw new Exception($"Failed to fetch Bitcoin UTXOs: {response.ReasonPhrase}");
            }

            var json = await response.Content.ReadAsStringAsync();
            var utxos = JsonSerializer.Deserialize<List<BlockstreamUtxo>>(json);
            if (utxos == null)
            {
                return 0m;
            }

            long totalSatoshis = utxos.Sum(u => u.value);
            return (decimal)totalSatoshis / 100_000_000m; // convert to BTC
        }

        public async Task<string> SendTransactionAsync(byte[] senderPrivateKey, string destinationAddress, decimal amount)
        {
            if (senderPrivateKey == null || senderPrivateKey.Length == 0)
                throw new ArgumentNullException(nameof(senderPrivateKey));
            if (string.IsNullOrWhiteSpace(destinationAddress))
                throw new ArgumentNullException(nameof(destinationAddress));
            if (amount <= 0)
                throw new ArgumentException("Amount must be greater than zero.", nameof(amount));

            var network = GetNBitcoinNetwork();
            var privateKey = new Key(senderPrivateKey);
            var senderAddress = privateKey.PubKey.GetAddress(ScriptPubKeyType.Segwit, network);

            BitcoinAddress destination;
            try
            {
                destination = BitcoinAddress.Create(destinationAddress, network);
            }
            catch (Exception ex)
            {
                throw new ArgumentException($"Invalid Bitcoin destination address: {ex.Message}", nameof(destinationAddress));
            }

            // 1. Fetch UTXOs
            var response = await _httpClient.GetAsync($"address/{senderAddress}/utxo");
            if (!response.IsSuccessStatusCode)
            {
                throw new Exception($"Failed to fetch UTXOs for sender address {senderAddress}: {response.ReasonPhrase}");
            }

            var json = await response.Content.ReadAsStringAsync();
            var utxos = JsonSerializer.Deserialize<List<BlockstreamUtxo>>(json);
            if (utxos == null || utxos.Count == 0)
            {
                throw new InvalidOperationException($"No UTXOs found for address {senderAddress}. Insufficient funds.");
            }

            // 2. Build Coins
            var coins = new List<Coin>();
            foreach (var utxo in utxos)
            {
                var txId = uint256.Parse(utxo.txid);
                var outPoint = new OutPoint(txId, utxo.vout);
                var coin = new Coin(outPoint, new TxOut(Money.Satoshis(utxo.value), senderAddress.ScriptPubKey));
                coins.Add(coin);
            }

            // 3. Build and Sign Transaction (using live /fee-estimates clamped to [2, 500] sat/vB, fallback 15 sat/vB)
            decimal satPerVByte = await ResolveSatPerVByteAsync();
            long satsPerKvB = (long)Math.Round(satPerVByte * 1000m, 0, MidpointRounding.AwayFromZero);

            var builder = network.CreateTransactionBuilder();
            Transaction tx;
            try
            {
                tx = builder
                    .AddCoins(coins)
                    .AddKeys(privateKey)
                    .Send(destination, Money.Coins(amount))
                    .SetChange(senderAddress)
                    .SendEstimatedFees(new FeeRate(Money.Satoshis(satsPerKvB)))
                    .BuildTransaction(sign: true);
            }
            catch (NotEnoughFundsException ex)
            {
                throw new InvalidOperationException($"Insufficient funds to cover amount and transaction fees. Details: {ex.Message}", ex);
            }

            // 4. Verify signatures
            if (!builder.Verify(tx, out var errors))
            {
                var errorStr = string.Join(", ", errors.Select(e => e.ToString()));
                throw new Exception($"Bitcoin transaction signing verification failed: {errorStr}");
            }

            // 5. Broadcast raw transaction hex
            var hex = tx.ToHex();
            var content = new StringContent(hex, Encoding.UTF8, "text/plain");
            var postResponse = await _httpClient.PostAsync("tx", content);
            var responseText = await postResponse.Content.ReadAsStringAsync();
            
            if (!postResponse.IsSuccessStatusCode)
            {
                throw new Exception($"Failed to broadcast Bitcoin transaction. Status: {postResponse.StatusCode}, Response: {responseText}");
            }

            return responseText.Trim(); // returns txid
        }

        public async Task<(int Confirmations, bool IsConfirmed, bool IsFailed)> GetTransactionConfirmationsAsync(string txHash)
        {
            if (string.IsNullOrWhiteSpace(txHash))
                return (0, false, false);

            try
            {
                var response = await _httpClient.GetAsync($"tx/{txHash}");
                if (!response.IsSuccessStatusCode)
                {
                    return (0, false, false);
                }

                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.TryGetProperty("status", out var statusProp))
                {
                    bool confirmed = statusProp.GetProperty("confirmed").GetBoolean();
                    if (confirmed)
                    {
                        long blockHeight = statusProp.GetProperty("block_height").GetInt64();
                        
                        var tipResponse = await _httpClient.GetAsync("blocks/tip/height");
                        if (tipResponse.IsSuccessStatusCode)
                        {
                            var tipStr = await tipResponse.Content.ReadAsStringAsync();
                            if (long.TryParse(tipStr.Trim(), out long tipHeight))
                            {
                                int confirmations = (int)(tipHeight - blockHeight + 1);
                                if (confirmations < 0) confirmations = 0;
                                return (confirmations, confirmations >= 3, false);
                            }
                        }
                        return (1, false, false);
                    }
                }
            }
            catch
            {
                // In case of transient REST API connection failures, retry later
            }

            return (0, false, false);
        }

        /// <summary>
        /// Computes the BTC fee given a sat/vByte fee rate and an estimated transaction size.
        /// Pure and independently testable without a live network connection.
        /// </summary>
        public static decimal ComputeBtcFee(decimal satPerVByte, int vBytes = 140)
        {
            return satPerVByte * vBytes / 100_000_000m;
        }

        /// <summary>
        /// Estimates the network fee (in BTC) for a standard segwit transfer (~140 vBytes) using
        /// the 6-block confirmation-target fee rate from the configured RPC's fee-estimates
        /// endpoint (Blockstream-compatible). Degrades to the same constant previously hardcoded
        /// in WalletService if the RPC is unconfigured or the response can't be parsed.
        /// </summary>
        private async Task<decimal> ResolveSatPerVByteAsync()
        {
            const decimal defaultSatPerVb = 15m;
            var rpcUrl = _options.Bitcoin.RpcUrl;
            if (string.IsNullOrWhiteSpace(rpcUrl))
            {
                return defaultSatPerVb;
            }

            try
            {
                var url = $"{rpcUrl.TrimEnd('/')}/fee-estimates";
                var response = await _httpClient.GetAsync(url);
                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadAsStringAsync();
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("6", out var sixBlockProp))
                    {
                        decimal satPerVb = sixBlockProp.GetDecimal();
                        return Math.Clamp(satPerVb, 2m, 500m);
                    }
                }
            }
            catch
            {
                // Degrade gracefully to default fee rate
            }

            return defaultSatPerVb;
        }

        public async Task<decimal> EstimateFeeAsync()
        {
            const decimal fallbackFee = 0.00005m;

            var rpcUrl = _options.Bitcoin.RpcUrl;
            if (string.IsNullOrWhiteSpace(rpcUrl))
            {
                return fallbackFee;
            }

            try
            {
                var url = $"{rpcUrl.TrimEnd('/')}/fee-estimates";
                var response = await _httpClient.GetAsync(url);
                if (!response.IsSuccessStatusCode)
                {
                    return fallbackFee;
                }

                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("6", out var sixBlockProp))
                {
                    decimal satPerVByte = sixBlockProp.GetDecimal();
                    return ComputeBtcFee(satPerVByte);
                }
            }
            catch
            {
                // In case of transient HTTP/parse failures, degrade to the safe fallback.
            }

            return fallbackFee;
        }

        private class BlockstreamUtxo
        {
            public string txid { get; set; } = string.Empty;
            public int vout { get; set; }
            public long value { get; set; }
        }
    }
}
