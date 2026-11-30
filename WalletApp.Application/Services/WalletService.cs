using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using NBitcoin;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Events;
using WalletApp.Domain.Interfaces;
using ITransactionRepository = WalletApp.Domain.Interfaces.ITransactionRepository;
using Transaction = WalletApp.Domain.Entities.Transaction;

namespace WalletApp.Application.Services
{
    public class WalletService : IWalletService
    {
        private readonly IWalletRepository _walletRepository;
        private readonly ITransactionRepository _transactionRepository;
        private readonly IOtpService _otpService;
        private readonly IKeyVaultService _keyVaultService;
        private readonly ISolanaBlockchainService _solanaService;
        private readonly IEthereumBlockchainService _ethereumService;
        private readonly IBitcoinBlockchainService _bitcoinService;
        private readonly IPriceOracle _priceOracle;
        private readonly ILedgerService _ledgerService;
        private readonly IConfiguration? _configuration;

        public WalletService(
            IWalletRepository walletRepository,
            ITransactionRepository transactionRepository,
            IOtpService otpService,
            IKeyVaultService keyVaultService,
            ISolanaBlockchainService solanaService,
            IEthereumBlockchainService ethereumService,
            IBitcoinBlockchainService bitcoinService,
            IPriceOracle priceOracle,
            ILedgerService ledgerService,
            IConfiguration? configuration = null)
        {
            _walletRepository = walletRepository;
            _transactionRepository = transactionRepository;
            _otpService = otpService;
            _keyVaultService = keyVaultService;
            _solanaService = solanaService;
            _ethereumService = ethereumService;
            _bitcoinService = bitcoinService;
            _priceOracle = priceOracle;
            _ledgerService = ledgerService;
            _configuration = configuration;
        }

        private bool IsChainMainnet(string chain)
        {
            var net = _configuration?[$"Blockchain:{chain}:Network"];
            return !string.IsNullOrWhiteSpace(net) &&
                   net.Equals("Mainnet", StringComparison.OrdinalIgnoreCase);
        }

        public async Task<List<Wallet>> CreateHdWalletsForUserAsync(User user)
        {
            // Generate a secure 12-word BIP39 mnemonic
            var mnemonic = new Mnemonic(Wordlist.English, WordCount.Twelve);
            var seed = mnemonic.DeriveSeed();
            var masterKey = ExtKey.CreateFromSeed(seed);

            var mnemonicBytes = Encoding.UTF8.GetBytes(mnemonic.ToString());
            user.EncryptedMnemonic = await _keyVaultService.EncryptPrivateKeyAsync(mnemonicBytes);
            Array.Clear(mnemonicBytes, 0, mnemonicBytes.Length);

            var wallets = new List<Wallet>();

            // 1. Ethereum / EVM Wallet (Mainnet or Sepolia driven by Blockchain:Ethereum:Network)
            bool ethMainnet = IsChainMainnet("Ethereum");
            string evmPath = "m/44'/60'/0'/0/0";
            var evmPrivateKeyBytes = masterKey.Derive(new KeyPath(evmPath)).PrivateKey.ToBytes();
            var evmPrivateKeyHex = Nethereum.Hex.HexConvertors.Extensions.HexByteConvertorExtensions.ToHex(evmPrivateKeyBytes);
            var evmAccount = new Nethereum.Web3.Accounts.Account(evmPrivateKeyHex);
            var encryptedEvmKey = await _keyVaultService.EncryptPrivateKeyAsync(evmPrivateKeyBytes);
            Array.Clear(evmPrivateKeyBytes, 0, evmPrivateKeyBytes.Length);

            var evmNetworkCode = ethMainnet ? "ETH_MAINNET" : "ETH_SEPOLIA";
            var evmWallet = new Wallet
            {
                UserId = user.Id,
                WalletName = "Ethereum Wallet",
                PublicAddress = evmAccount.Address,
                EncryptedPrivateKey = encryptedEvmKey,
                BlockchainNetwork = evmNetworkCode,
                DerivationPath = evmPath,
                IsPrimary = true
            };
            evmWallet.RaiseDomainEvent(WalletCreatedDomainEvent.Create(evmWallet.Id, evmWallet.UserId, evmWallet.PublicAddress, evmWallet.BlockchainNetwork));
            wallets.Add(evmWallet);

            // 2. Bitcoin Wallet (BIP-84 native SegWit m/84'/0'/0'/0/0 on Mainnet, m/84'/1'/0'/0/0 on Testnet)
            bool btcMainnet = IsChainMainnet("Bitcoin");
            string btcPath = btcMainnet ? "m/84'/0'/0'/0/0" : "m/84'/1'/0'/0/0";
            var btcNetwork = btcMainnet ? Network.Main : Network.TestNet;
            var btcPrivateKey = masterKey.Derive(new KeyPath(btcPath)).PrivateKey;
            var btcAddress = btcPrivateKey.PubKey.GetAddress(ScriptPubKeyType.Segwit, btcNetwork).ToString();
            var btcPrivateKeyBytes = btcPrivateKey.ToBytes();
            var encryptedBtcKey = await _keyVaultService.EncryptPrivateKeyAsync(btcPrivateKeyBytes);
            Array.Clear(btcPrivateKeyBytes, 0, btcPrivateKeyBytes.Length);

            var btcNetworkCode = btcMainnet ? "BTC_MAINNET" : "BTC_TESTNET";
            var btcWallet = new Wallet
            {
                UserId = user.Id,
                WalletName = "Bitcoin Wallet",
                PublicAddress = btcAddress,
                EncryptedPrivateKey = encryptedBtcKey,
                BlockchainNetwork = btcNetworkCode,
                DerivationPath = btcPath,
                IsPrimary = true
            };
            btcWallet.RaiseDomainEvent(WalletCreatedDomainEvent.Create(btcWallet.Id, btcWallet.UserId, btcWallet.PublicAddress, btcWallet.BlockchainNetwork));
            wallets.Add(btcWallet);

            // 3. Solana Wallet (Mainnet or Devnet driven by Blockchain:Solana:Network)
            bool solMainnet = IsChainMainnet("Solana");
            var solanaWalletLib = new Solnet.Wallet.Wallet(mnemonic.ToString());
            var solAccount = solanaWalletLib.GetAccount(0);
            var solPrivateKeyBytes = (byte[])solAccount.PrivateKey.KeyBytes.Clone();
            var encryptedSolKey = await _keyVaultService.EncryptPrivateKeyAsync(solPrivateKeyBytes);
            Array.Clear(solPrivateKeyBytes, 0, solPrivateKeyBytes.Length);

            var solNetworkCode = solMainnet ? "SOL_MAINNET" : "SOL_DEVNET";
            var solWallet = new Wallet
            {
                UserId = user.Id,
                WalletName = "Solana Wallet",
                PublicAddress = solAccount.PublicKey.Key,
                EncryptedPrivateKey = encryptedSolKey,
                BlockchainNetwork = solNetworkCode,
                DerivationPath = "m/44'/501'/0'/0'",
                IsPrimary = true
            };
            solWallet.RaiseDomainEvent(WalletCreatedDomainEvent.Create(solWallet.Id, solWallet.UserId, solWallet.PublicAddress, solWallet.BlockchainNetwork));
            wallets.Add(solWallet);

            foreach (var wallet in wallets)
            {
                await _walletRepository.AddAsync(wallet);
            }
            await _walletRepository.SaveChangesAsync();

            return wallets;
        }

        public async Task<WalletBalanceResponse> GetBalancesAsync(Guid userId)
        {
            var wallets = await _walletRepository.GetByUserIdAsync(userId);
            var assets = new List<AssetBalance>();
            decimal totalUsd = 0;

            // Fiat/cash balance (e.g. funded via Card / PayPal) — 1 USD = 1 USD.
            decimal cashUsd = await _ledgerService.GetBalanceAsync(userId, "USD");
            if (cashUsd > 0)
            {
                assets.Add(new AssetBalance("USD", "Saldo en efectivo (USD)", cashUsd, cashUsd, string.Empty));
                totalUsd += cashUsd;
            }

            var prices = await _priceOracle.GetUsdPricesAsync();
            decimal btcPrice = prices.GetValueOrDefault("BTC", 0m);
            decimal ethPrice = prices.GetValueOrDefault("ETH", 0m);
            decimal usdcPrice = prices.GetValueOrDefault("USDC", 1.00m);
            decimal solPrice = prices.GetValueOrDefault("SOL", 0m);

            foreach (var wallet in wallets)
            {
                var net = (wallet.BlockchainNetwork ?? string.Empty).ToUpperInvariant();

                if (net is "ETH_SEPOLIA" or "ETH_MAINNET" or "ETH")
                {
                    bool isMainnet = net is "ETH_MAINNET" or "ETH";
                    decimal ethBalance = 0m;
                    try
                    {
                        ethBalance = await _ethereumService.GetBalanceAsync(wallet.PublicAddress);
                    }
                    catch
                    {
                        // Fallback as 0 if RPC is unavailable
                    }

                    decimal ethUsd = ethBalance * ethPrice;
                    assets.Add(new AssetBalance(
                        "ETH",
                        isMainnet ? "Ethereum" : "Ethereum (Sepolia)",
                        ethBalance,
                        ethUsd,
                        wallet.PublicAddress));

                    decimal usdcBalance = await _ethereumService.GetUsdcBalanceAsync(wallet.PublicAddress);
                    decimal usdcUsd = usdcBalance * usdcPrice;
                    assets.Add(new AssetBalance(
                        "USDC",
                        isMainnet ? "USD Coin (Ethereum)" : "USD Coin (Sepolia)",
                        usdcBalance,
                        usdcUsd,
                        wallet.PublicAddress));

                    totalUsd += ethUsd + usdcUsd;
                }
                else if (net is "BTC_TESTNET" or "BTC_MAINNET" or "BTC")
                {
                    bool isMainnet = net is "BTC_MAINNET" or "BTC";
                    decimal btcBalance = 0m;
                    try
                    {
                        btcBalance = await _bitcoinService.GetBalanceAsync(wallet.PublicAddress);
                    }
                    catch
                    {
                        // Fallback as 0 if RPC/API is unavailable
                    }

                    decimal btcUsd = btcBalance * btcPrice;
                    assets.Add(new AssetBalance(
                        "BTC",
                        isMainnet ? "Bitcoin" : "Bitcoin (Testnet)",
                        btcBalance,
                        btcUsd,
                        wallet.PublicAddress));

                    totalUsd += btcUsd;
                }
                else if (net is "SOL_DEVNET" or "SOL_MAINNET" or "SOL")
                {
                    bool isMainnet = net is "SOL_MAINNET" or "SOL";
                    decimal solBalance = 0m;
                    try
                    {
                        solBalance = await _solanaService.GetBalanceAsync(wallet.PublicAddress);
                    }
                    catch
                    {
                        // Fallback as 0 if RPC is unavailable
                    }

                    decimal solUsd = solBalance * solPrice;
                    assets.Add(new AssetBalance(
                        "SOL",
                        isMainnet ? "Solana" : "Solana (Devnet)",
                        solBalance,
                        solUsd,
                        wallet.PublicAddress));

                    totalUsd += solUsd;

                    decimal solUsdc = await _solanaService.GetUsdcBalanceAsync(wallet.PublicAddress);
                    assets.Add(new AssetBalance(
                        "USDC",
                        "USD Coin (Solana)",
                        solUsdc,
                        solUsdc * usdcPrice,
                        wallet.PublicAddress));
                    totalUsd += solUsdc * usdcPrice;
                }
            }

            return new WalletBalanceResponse(totalUsd, assets);
        }

        public async Task<SendCryptoResponse> SendCryptoAsync(Guid userId, SendCryptoRequest request)
        {
            if (request.Amount <= 0)
                return new SendCryptoResponse(false, null, "Transfer amount must be greater than zero.");

            if (string.IsNullOrWhiteSpace(request.ToAddress))
                return new SendCryptoResponse(false, null, "Invalid destination wallet address.");

            var requestedNet = (request.BlockchainNetwork ?? string.Empty).Trim().ToUpperInvariant();
            bool isUsdc = string.Equals(request.TokenSymbol, "USDC", StringComparison.OrdinalIgnoreCase)
                          || requestedNet is "USDC_ETH" or "USDC_SOL";

            // 1. Fetch Wallet before consuming single-use OTP so typos/missing network don't burn the code
            var wallet = await _walletRepository.GetPrimaryWalletAsync(userId, requestedNet);
            if (wallet == null)
            {
                var userWallets = await _walletRepository.GetByUserIdAsync(userId);
                if (requestedNet is "ETH" or "ETH_MAINNET" or "ETH_SEPOLIA" or "USDC_ETH")
                {
                    wallet = userWallets.FirstOrDefault(w => w.IsPrimary && w.BlockchainNetwork.StartsWith("ETH", StringComparison.OrdinalIgnoreCase));
                }
                else if (requestedNet is "SOL" or "SOL_MAINNET" or "SOL_DEVNET" or "USDC_SOL")
                {
                    wallet = userWallets.FirstOrDefault(w => w.IsPrimary && w.BlockchainNetwork.StartsWith("SOL", StringComparison.OrdinalIgnoreCase));
                }
                else if (requestedNet is "BTC" or "BTC_MAINNET" or "BTC_TESTNET")
                {
                    wallet = userWallets.FirstOrDefault(w => w.IsPrimary && w.BlockchainNetwork.StartsWith("BTC", StringComparison.OrdinalIgnoreCase));
                }
            }

            if (wallet == null)
            {
                return new SendCryptoResponse(false, null, $"No active wallet found for network: {request.BlockchainNetwork}");
            }

            // 2. Verify single-use OTP only after input & wallet checks succeed
            bool isOtpValid = await _otpService.VerifyOtpAsync(userId, Domain.Enums.OtpPurpose.TransactionConfirm, request.OtpCode);
            if (!isOtpValid)
            {
                return new SendCryptoResponse(false, null, "Invalid or expired verification OTP.");
            }

            var chainNet = wallet.BlockchainNetwork.ToUpperInvariant();

            // 3. Decrypt Private Key
            byte[] privateKeyBytes = await _keyVaultService.DecryptPrivateKeyAsync(wallet.EncryptedPrivateKey);

            try
            {
                string txHash;
                decimal fee;
                string persistedNetwork = wallet.BlockchainNetwork;

                if (chainNet.StartsWith("ETH", StringComparison.Ordinal))
                {
                    if (isUsdc)
                    {
                        txHash = await _ethereumService.SendUsdcAsync(privateKeyBytes, request.ToAddress, request.Amount);
                        persistedNetwork = "USDC_ETH";
                    }
                    else
                    {
                        txHash = await _ethereumService.SendTransactionAsync(privateKeyBytes, request.ToAddress, request.Amount);
                    }
                    fee = await SafeEstimateFeeAsync(_ethereumService.EstimateFeeAsync);
                }
                else if (chainNet.StartsWith("BTC", StringComparison.Ordinal))
                {
                    if (isUsdc)
                        return new SendCryptoResponse(false, null, "USDC transfers are not supported on the Bitcoin network.");

                    txHash = await _bitcoinService.SendTransactionAsync(privateKeyBytes, request.ToAddress, request.Amount);
                    fee = await SafeEstimateFeeAsync(_bitcoinService.EstimateFeeAsync);
                }
                else if (chainNet.StartsWith("SOL", StringComparison.Ordinal))
                {
                    if (isUsdc)
                    {
                        txHash = await _solanaService.SendUsdcAsync(privateKeyBytes, request.ToAddress, request.Amount);
                        persistedNetwork = "USDC_SOL";
                    }
                    else
                    {
                        txHash = await _solanaService.SendTransactionAsync(privateKeyBytes, request.ToAddress, request.Amount);
                    }
                    fee = await SafeEstimateFeeAsync(_solanaService.EstimateFeeAsync);
                }
                else
                {
                    return new SendCryptoResponse(false, null, $"Unsupported wallet network: {wallet.BlockchainNetwork}");
                }

                // 4. Save transaction in DB
                var dbTx = new Transaction
                {
                    FromWalletId = wallet.Id,
                    ToAddress = request.ToAddress,
                    Amount = request.Amount,
                    Fee = fee,
                    BlockchainTxHash = txHash,
                    Status = Domain.Enums.TransactionStatus.Pending,
                    BlockchainNetwork = persistedNetwork,
                    Confirmations = 0,
                    RequiredConfirmations = 3,
                    OtpVerifiedAt = DateTime.UtcNow,
                    ConfirmedAt = null
                };

                dbTx.RaiseDomainEvent(TransactionCompletedDomainEvent.Create(dbTx.Id, userId, dbTx.Amount, dbTx.BlockchainNetwork, dbTx.BlockchainTxHash));

                await _transactionRepository.AddAsync(dbTx);
                await _transactionRepository.SaveChangesAsync();

                return new SendCryptoResponse(true, txHash, null);
            }
            catch (Exception ex)
            {
                return new SendCryptoResponse(false, null, $"Transaction failed: {SanitizeBlockchainError(ex.Message)}");
            }
            finally
            {
                Array.Clear(privateKeyBytes, 0, privateKeyBytes.Length);
            }
        }

        private static async Task<decimal> SafeEstimateFeeAsync(Func<Task<decimal>> estimator)
        {
            try
            {
                return await estimator();
            }
            catch
            {
                return 0m;
            }
        }

        private static string SanitizeBlockchainError(string? rawMessage)
        {
            if (string.IsNullOrWhiteSpace(rawMessage))
                return "Unable to broadcast transaction.";

            // Scrub any embedded HTTP(S) RPC URLs so private provider API keys are never returned to clients.
            return System.Text.RegularExpressions.Regex.Replace(rawMessage, @"https?://\S+", "[rpc-endpoint]");
        }

        public Task<SwapResponse> SwapCryptoAsync(Guid userId, SwapRequest request)
        {
            return Task.FromResult(new SwapResponse(false, null, "Crypto swap is not available yet."));
        }

        public async Task<PagedResult<TransactionDto>> GetTransactionHistoryAsync(Guid userId, int page, int pageSize)
        {
            (page, pageSize) = PagedResult<TransactionDto>.Normalize(page, pageSize);

            var wallets = await _walletRepository.GetByUserIdAsync(userId);
            var walletIds = wallets.Select(w => w.Id).ToList();
            var addresses = wallets
                .Select(w => w.PublicAddress)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            IReadOnlyList<Transaction> pageRows;
            int total;

            if (_transactionRepository is IPagedTransactionRepository pagedRepo)
            {
                (pageRows, total) = await pagedRepo.GetPagedHistoryAsync(walletIds, addresses.ToList(), page, pageSize);
            }
            else
            {
                var txs = (await _transactionRepository.FindAsync(
                    t => (t.FromWalletId.HasValue && walletIds.Contains(t.FromWalletId.Value))
                        || (t.ToAddress != null && addresses.Contains(t.ToAddress)))).ToList();

                total = txs.Count;
                pageRows = txs
                    .OrderByDescending(t => t.CreatedAt)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .ToList();
            }

            var items = pageRows
                .Select(t =>
                {
                    var isIncoming = addresses.Contains(t.ToAddress)
                        && (!t.FromWalletId.HasValue || !walletIds.Contains(t.FromWalletId.Value));

                    return new TransactionDto(
                        t.Id,
                        t.BlockchainNetwork ?? "ETH_SEPOLIA",
                        t.FromWallet?.PublicAddress ?? "Unknown",
                        t.ToAddress,
                        t.Amount,
                        t.Fee,
                        t.BlockchainTxHash,
                        t.Status.ToString(),
                        t.CreatedAt,
                        t.ConfirmedAt,
                        isIncoming);
                })
                .ToList();

            return new PagedResult<TransactionDto>(items, page, pageSize, total);
        }
    }
}
