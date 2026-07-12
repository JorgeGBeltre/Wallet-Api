using System;
using System.Numerics;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.Blockchain
{
    public class EthereumBlockchainService : IEthereumBlockchainService
    {
        private readonly BlockchainOptions _options;

        public EthereumBlockchainService(IOptions<BlockchainOptions> options)
        {
            _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        }

        public async Task<bool> IsHealthyAsync()
        {
            var rpcUrl = _options.Ethereum.RpcUrl;
            // Unconfigured (empty) or the documented sample placeholder -> not connected.
            if (string.IsNullOrWhiteSpace(rpcUrl) || rpcUrl.Contains("your-api-key"))
                return false;

            try
            {
                var web3 = new Web3(rpcUrl);
                var blockNumber = await web3.Eth.Blocks.GetBlockNumber.SendRequestAsync();
                return blockNumber != null;
            }
            catch
            {
                return false;
            }
        }

        public async Task<decimal> GetBalanceAsync(string publicKey)
        {
            if (string.IsNullOrWhiteSpace(publicKey))
                throw new ArgumentNullException(nameof(publicKey));

            var rpcUrl = _options.Ethereum.RpcUrl;
            if (string.IsNullOrWhiteSpace(rpcUrl))
            {
                throw new InvalidOperationException("Ethereum RPC URL is not configured.");
            }

            var web3 = new Web3(rpcUrl);
            var balanceWei = await web3.Eth.GetBalance.SendRequestAsync(publicKey);
            return Web3.Convert.FromWei(balanceWei.Value);
        }

        public async Task<string> SendTransactionAsync(byte[] senderPrivateKey, string destinationAddress, decimal amount)
        {
            if (senderPrivateKey == null || senderPrivateKey.Length == 0)
                throw new ArgumentNullException(nameof(senderPrivateKey));
            if (string.IsNullOrWhiteSpace(destinationAddress))
                throw new ArgumentNullException(nameof(destinationAddress));

            var rpcUrl = _options.Ethereum.RpcUrl;
            if (string.IsNullOrWhiteSpace(rpcUrl))
            {
                throw new InvalidOperationException("Ethereum RPC URL is not configured.");
            }

            var hexKey = Nethereum.Hex.HexConvertors.Extensions.HexByteConvertorExtensions.ToHex(senderPrivateKey);
            var account = new Account(hexKey);
            var web3 = new Web3(account, rpcUrl);

            var transactionService = web3.Eth.GetEtherTransferService();
            // Send the transaction and return the hash immediately without waiting for confirmation
            var txHash = await transactionService.TransferEtherAsync(destinationAddress, amount);
            
            if (string.IsNullOrWhiteSpace(txHash))
            {
                throw new Exception("Ethereum transaction broadcast did not return a transaction hash.");
            }

            return txHash;
        }

        public async Task<(int Confirmations, bool IsConfirmed, bool IsFailed)> GetTransactionConfirmationsAsync(string txHash)
        {
            if (string.IsNullOrWhiteSpace(txHash))
                return (0, false, false);

            var rpcUrl = _options.Ethereum.RpcUrl;
            if (string.IsNullOrWhiteSpace(rpcUrl))
            {
                return (0, false, false);
            }

            try
            {
                var web3 = new Web3(rpcUrl);
                var receipt = await web3.Eth.Transactions.GetTransactionReceipt.SendRequestAsync(txHash);
                if (receipt == null)
                {
                    return (0, false, false); // Pending/not mined yet
                }

                if (receipt.Status == null || receipt.Status.Value == 0)
                {
                    return (0, false, true); // Transaction failed
                }

                var currentBlock = await web3.Eth.Blocks.GetBlockNumber.SendRequestAsync();
                int confirmations = (int)(currentBlock.Value - receipt.BlockNumber.Value + 1);
                
                if (confirmations < 0) confirmations = 0;

                bool isConfirmed = confirmations >= 3;
                return (confirmations, isConfirmed, false);
            }
            catch
            {
                // In case of transient RPC connection failures, retry later
            }

            return (0, false, false);
        }

        public async Task<decimal> GetTokenBalanceAsync(string ownerAddress, string tokenContract, int decimals)
        {
            if (string.IsNullOrWhiteSpace(ownerAddress) || string.IsNullOrWhiteSpace(tokenContract))
            {
                return 0m;
            }

            var rpcUrl = _options.Ethereum.RpcUrl;
            if (string.IsNullOrWhiteSpace(rpcUrl))
            {
                return 0m;
            }

            try
            {
                var web3 = new Web3(rpcUrl);
                var erc20Service = web3.Eth.ERC20.GetContractService(tokenContract);
                BigInteger rawBalance = await erc20Service.BalanceOfQueryAsync(ownerAddress);
                return ScaleFromBaseUnits(rawBalance, decimals);
            }
            catch
            {
                // In case of transient RPC connection failures or contract errors, degrade to zero.
            }

            return 0m;
        }

        public async Task<decimal> GetUsdcBalanceAsync(string ownerAddress)
        {
            var contract = _options.Ethereum.UsdcContract;
            if (string.IsNullOrWhiteSpace(contract))
            {
                return 0m;
            }

            return await GetTokenBalanceAsync(ownerAddress, contract, _options.Ethereum.UsdcDecimals);
        }

        /// <summary>
        /// Scales a raw ERC-20 base-unit balance (as returned on-chain) into a decimal
        /// human-readable amount, e.g. 12_340_000 with 6 decimals => 12.34.
        /// Pure and independently testable without a live RPC connection.
        /// </summary>
        public static decimal ScaleFromBaseUnits(BigInteger raw, int decimals)
        {
            return (decimal)raw / (decimal)BigInteger.Pow(10, decimals);
        }

        /// <summary>
        /// Computes the ETH fee for a transfer given a gas price (in wei) and gas limit.
        /// Pure and independently testable without a live RPC connection.
        /// </summary>
        public static decimal ComputeEthFee(BigInteger gasPriceWei, int gasLimit = 21000)
        {
            return Web3.Convert.FromWei(gasPriceWei * gasLimit);
        }

        /// <summary>
        /// Estimates the network fee (in ETH) for a standard transfer based on the current gas
        /// price. Degrades to the same constant previously hardcoded in WalletService if the RPC
        /// is unconfigured or unreachable, so behavior is never worse than before.
        /// </summary>
        public async Task<decimal> EstimateFeeAsync()
        {
            const decimal fallbackFee = 0.00012m;

            var rpcUrl = _options.Ethereum.RpcUrl;
            if (string.IsNullOrWhiteSpace(rpcUrl))
            {
                return fallbackFee;
            }

            try
            {
                var web3 = new Web3(rpcUrl);
                var gasPrice = await web3.Eth.GasPrice.SendRequestAsync();
                return ComputeEthFee(gasPrice.Value);
            }
            catch
            {
                // In case of transient RPC connection failures, degrade to the safe fallback.
            }

            return fallbackFee;
        }
    }
}
