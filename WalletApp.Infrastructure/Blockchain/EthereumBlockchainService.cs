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
        public const string MainnetUsdcContract = "0xA0b86991c6218b36c1d19D4a2e9Eb0cE3606eB48";
        private readonly BlockchainOptions _options;

        public EthereumBlockchainService(IOptions<BlockchainOptions> options)
        {
            _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        }

        private string? ResolveUsdcContract()
        {
            if (!string.IsNullOrWhiteSpace(_options.Ethereum.UsdcContract))
                return _options.Ethereum.UsdcContract;

            return _options.Ethereum.IsMainnet ? MainnetUsdcContract : null;
        }

        public async Task<bool> IsHealthyAsync()
        {
            var rpcUrl = _options.Ethereum.RpcUrl;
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
            int chainId = _options.Ethereum.IsMainnet ? 1 : 11155111;
            var account = new Account(hexKey, chainId);
            var web3 = new Web3(account, rpcUrl);

            var transactionService = web3.Eth.GetEtherTransferService();
            var txHash = await transactionService.TransferEtherAsync(destinationAddress, amount);

            if (string.IsNullOrWhiteSpace(txHash))
            {
                throw new Exception("Ethereum transaction broadcast did not return a transaction hash.");
            }

            return txHash;
        }

        public async Task<string> SendUsdcAsync(byte[] senderPrivateKey, string destinationAddress, decimal amount)
        {
            if (senderPrivateKey == null || senderPrivateKey.Length == 0)
                throw new ArgumentNullException(nameof(senderPrivateKey));
            if (string.IsNullOrWhiteSpace(destinationAddress))
                throw new ArgumentNullException(nameof(destinationAddress));
            if (amount <= 0)
                throw new ArgumentException("Amount must be greater than zero.", nameof(amount));

            var rpcUrl = _options.Ethereum.RpcUrl;
            if (string.IsNullOrWhiteSpace(rpcUrl))
                throw new InvalidOperationException("Ethereum RPC URL is not configured.");

            var contract = ResolveUsdcContract();
            if (string.IsNullOrWhiteSpace(contract))
                throw new InvalidOperationException("Ethereum USDC contract address (Blockchain:Ethereum:UsdcContract) is not configured.");

            int decimals = _options.Ethereum.UsdcDecimals > 0 ? _options.Ethereum.UsdcDecimals : 6;
            BigInteger rawAmount = ScaleToBaseUnits(amount, decimals);

            var hexKey = Nethereum.Hex.HexConvertors.Extensions.HexByteConvertorExtensions.ToHex(senderPrivateKey);
            int chainId = _options.Ethereum.IsMainnet ? 1 : 11155111;
            var account = new Account(hexKey, chainId);
            var web3 = new Web3(account, rpcUrl);

            var erc20Service = web3.Eth.ERC20.GetContractService(contract);
            var senderBalance = await erc20Service.BalanceOfQueryAsync(account.Address);
            if (senderBalance < rawAmount)
                throw new InvalidOperationException("Insufficient USDC balance on Ethereum wallet.");

            var txHash = await erc20Service.TransferRequestAsync(destinationAddress, rawAmount);
            if (string.IsNullOrWhiteSpace(txHash))
                throw new Exception("Ethereum ERC-20 USDC broadcast did not return a transaction hash.");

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
                    return (0, false, false);
                }

                if (receipt.Status == null || receipt.Status.Value == 0)
                {
                    return (0, false, true);
                }

                var currentBlock = await web3.Eth.Blocks.GetBlockNumber.SendRequestAsync();
                int confirmations = (int)(currentBlock.Value - receipt.BlockNumber.Value + 1);

                if (confirmations < 0) confirmations = 0;

                bool isConfirmed = confirmations >= 3;
                return (confirmations, isConfirmed, false);
            }
            catch
            {
                // Transient RPC failure; retry later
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
                // Degrade gracefully to zero
            }

            return 0m;
        }

        public async Task<decimal> GetUsdcBalanceAsync(string ownerAddress)
        {
            var contract = ResolveUsdcContract();
            if (string.IsNullOrWhiteSpace(contract))
            {
                return 0m;
            }

            return await GetTokenBalanceAsync(ownerAddress, contract, _options.Ethereum.UsdcDecimals);
        }

        public static decimal ScaleFromBaseUnits(BigInteger raw, int decimals)
        {
            return (decimal)raw / (decimal)BigInteger.Pow(10, decimals);
        }

        public static BigInteger ScaleToBaseUnits(decimal amount, int decimals)
        {
            decimal multiplier = (decimal)BigInteger.Pow(10, decimals);
            decimal scaled = Math.Round(amount * multiplier, 0, MidpointRounding.AwayFromZero);
            return new BigInteger(scaled);
        }

        public static decimal ComputeEthFee(BigInteger gasPriceWei, int gasLimit = 21000)
        {
            return Web3.Convert.FromWei(gasPriceWei * gasLimit);
        }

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
                // Degrade to safe fallback
            }

            return fallbackFee;
        }
    }
}
