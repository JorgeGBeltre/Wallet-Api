using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NBitcoin;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;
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

        public WalletService(
            IWalletRepository walletRepository,
            ITransactionRepository transactionRepository,
            IOtpService otpService,
            IKeyVaultService keyVaultService,
            ISolanaBlockchainService solanaService,
            IEthereumBlockchainService ethereumService,
            IBitcoinBlockchainService bitcoinService,
            IPriceOracle priceOracle,
            ILedgerService ledgerService)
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
        }

        public async Task<List<Wallet>> CreateHdWalletsForUserAsync(User user)
        {
            // Generate a secure 12-word BIP39 mnemonic
            var mnemonic = new NBitcoin.Mnemonic(NBitcoin.Wordlist.English, NBitcoin.WordCount.Twelve);
            var seed = mnemonic.DeriveSeed();
            var masterKey = NBitcoin.ExtKey.CreateFromSeed(seed);

            // Persist the mnemonic ENCRYPTED (same envelope encryption used for private
            // keys) so the real recovery phrase can later be exported to the user under
            // the password+OTP gated flow. Never store it in plaintext.
            var mnemonicBytes = Encoding.UTF8.GetBytes(mnemonic.ToString());
            user.EncryptedMnemonic = await _keyVaultService.EncryptPrivateKeyAsync(mnemonicBytes);
            Array.Clear(mnemonicBytes, 0, mnemonicBytes.Length);

            var wallets = new List<Wallet>();

            // 1. Ethereum / EVM Wallet (Sepolia Testnet as primary)
            string evmPath = "m/44'/60'/0'/0/0";
            var evmPrivateKeyBytes = masterKey.Derive(new NBitcoin.KeyPath(evmPath)).PrivateKey.ToBytes();
            var evmPrivateKeyHex = Nethereum.Hex.HexConvertors.Extensions.HexByteConvertorExtensions.ToHex(evmPrivateKeyBytes);
            var evmAccount = new Nethereum.Web3.Accounts.Account(evmPrivateKeyHex);
            var encryptedEvmKey = await _keyVaultService.EncryptPrivateKeyAsync(evmPrivateKeyBytes);

            var evmWallet = new Wallet
            {
                UserId = user.Id,
                WalletName = "EVM Wallet 01",
                PublicAddress = evmAccount.Address,
                EncryptedPrivateKey = encryptedEvmKey,
                BlockchainNetwork = "ETH_SEPOLIA",
                DerivationPath = evmPath,
                IsPrimary = true
            };
            evmWallet.RaiseDomainEvent(WalletCreatedDomainEvent.Create(evmWallet.Id, evmWallet.UserId, evmWallet.PublicAddress, evmWallet.BlockchainNetwork));
            wallets.Add(evmWallet);

            // 2. Bitcoin Wallet (BTC Testnet as primary)
            string btcPath = "m/44'/0'/0'/0/0";
            var btcPrivateKey = masterKey.Derive(new NBitcoin.KeyPath(btcPath)).PrivateKey;
            var btcAddress = btcPrivateKey.PubKey.GetAddress(NBitcoin.ScriptPubKeyType.Segwit, NBitcoin.Network.TestNet).ToString();
            var btcPrivateKeyBytes = btcPrivateKey.ToBytes();
            var encryptedBtcKey = await _keyVaultService.EncryptPrivateKeyAsync(btcPrivateKeyBytes);

            var btcWallet = new Wallet
            {
                UserId = user.Id,
                WalletName = "BTC Wallet 01",
                PublicAddress = btcAddress,
                EncryptedPrivateKey = encryptedBtcKey,
                BlockchainNetwork = "BTC_TESTNET",
                DerivationPath = btcPath,
                IsPrimary = true
            };
            btcWallet.RaiseDomainEvent(WalletCreatedDomainEvent.Create(btcWallet.Id, btcWallet.UserId, btcWallet.PublicAddress, btcWallet.BlockchainNetwork));
            wallets.Add(btcWallet);

            // 3. Solana Wallet (Devnet as primary)
            var solanaWalletLib = new Solnet.Wallet.Wallet(mnemonic.ToString());
            var solAccount = solanaWalletLib.GetAccount(0);
            var encryptedSolKey = await _keyVaultService.EncryptPrivateKeyAsync(solAccount.PrivateKey.KeyBytes);

            var solWallet = new Wallet
            {
                UserId = user.Id,
                WalletName = "Solana Wallet 01",
                PublicAddress = solAccount.PublicKey.Key,
                EncryptedPrivateKey = encryptedSolKey,
                BlockchainNetwork = "SOL_DEVNET",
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

            // Fiat/cash balance (e.g. funded via PayPal) — 1 USD = 1 USD.
            decimal cashUsd = await _ledgerService.GetBalanceAsync(userId, "USD");
            if (cashUsd > 0)
            {
                assets.Add(new AssetBalance("USD", "Saldo en efectivo (USD)", cashUsd, cashUsd, string.Empty));
                totalUsd += cashUsd;
            }

            // Live USD spot prices (cached + graceful fallback inside the oracle).
            var prices = await _priceOracle.GetUsdPricesAsync();
            decimal btcPrice = prices.GetValueOrDefault("BTC", 0m);
            decimal ethPrice = prices.GetValueOrDefault("ETH", 0m);
            decimal usdcPrice = prices.GetValueOrDefault("USDC", 1.00m);
            decimal solPrice = prices.GetValueOrDefault("SOL", 0m);

            foreach (var wallet in wallets)
            {
                if (wallet.BlockchainNetwork == "ETH_SEPOLIA")
                {
                    decimal ethBalance = 0m;
                    try
                    {
                        ethBalance = await _ethereumService.GetBalanceAsync(wallet.PublicAddress);
                    }
                    catch (Exception)
                    {
                        // Fallback/log balance as 0 if RPC is unavailable
                    }
                    decimal ethUsd = ethBalance * ethPrice;
                    assets.Add(new AssetBalance("ETH", "Ethereum (Sepolia)", ethBalance, ethUsd, wallet.PublicAddress));
                    
                    // Real USDC ERC-20 balance for the EVM wallet.
                    decimal usdcBalance = await _ethereumService.GetUsdcBalanceAsync(wallet.PublicAddress);
                    decimal usdcUsd = usdcBalance * usdcPrice;
                    assets.Add(new AssetBalance("USDC", "USD Coin (Sepolia)", usdcBalance, usdcUsd, wallet.PublicAddress));

                    totalUsd += ethUsd + usdcUsd;
                }
                else if (wallet.BlockchainNetwork == "BTC_TESTNET")
                {
                    decimal btcBalance = 0m;
                    try
                    {
                        btcBalance = await _bitcoinService.GetBalanceAsync(wallet.PublicAddress);
                    }
                    catch (Exception)
                    {
                        // Fallback/log balance as 0 if RPC/API is unavailable
                    }
                    decimal btcUsd = btcBalance * btcPrice;
                    assets.Add(new AssetBalance("BTC", "Bitcoin (Testnet)", btcBalance, btcUsd, wallet.PublicAddress));

                    totalUsd += btcUsd;
                }
                else if (wallet.BlockchainNetwork == "SOL_DEVNET")
                {
                    // Real blockchain call for Solana
                    decimal solBalance = await _solanaService.GetBalanceAsync(wallet.PublicAddress);
                    decimal solUsd = solBalance * solPrice;
                    assets.Add(new AssetBalance("SOL", "Solana (Devnet)", solBalance, solUsd, wallet.PublicAddress));

                    totalUsd += solUsd;

                    // Real USDC SPL token balance for the Solana wallet.
                    decimal solUsdc = await _solanaService.GetUsdcBalanceAsync(wallet.PublicAddress);
                    assets.Add(new AssetBalance("USDC", "USD Coin (Solana)", solUsdc, solUsdc * usdcPrice, wallet.PublicAddress));
                    totalUsd += solUsdc * usdcPrice;
                }
            }

            return new WalletBalanceResponse(totalUsd, assets);
        }

        public async Task<SendCryptoResponse> SendCryptoAsync(Guid userId, SendCryptoRequest request)
        {
            // 1. Verify OTP first
            bool isOtpValid = await _otpService.VerifyOtpAsync(userId, Domain.Enums.OtpPurpose.TransactionConfirm, request.OtpCode);
            if (!isOtpValid)
            {
                return new SendCryptoResponse(false, null, "Invalid or expired verification OTP.");
            }

            // 2. Fetch Wallet
            var wallet = await _walletRepository.GetPrimaryWalletAsync(userId, request.BlockchainNetwork);
            if (wallet == null)
            {
                return new SendCryptoResponse(false, null, $"No active wallet found for network: {request.BlockchainNetwork}");
            }

            // 3. Decrypt Private Key
            byte[] privateKeyBytes = await _keyVaultService.DecryptPrivateKeyAsync(wallet.EncryptedPrivateKey);
            
            try
            {
                string txHash = string.Empty;
                decimal fee = 0.0005m;

                if (request.BlockchainNetwork == "ETH_SEPOLIA")
                {
                    txHash = await _ethereumService.SendTransactionAsync(privateKeyBytes, request.ToAddress, request.Amount);
                    fee = await _ethereumService.EstimateFeeAsync();
                }
                else if (request.BlockchainNetwork == "BTC_TESTNET")
                {
                    txHash = await _bitcoinService.SendTransactionAsync(privateKeyBytes, request.ToAddress, request.Amount);
                    fee = await _bitcoinService.EstimateFeeAsync();
                }
                else if (request.BlockchainNetwork == "SOL_DEVNET")
                {
                    // Real transaction broadcast to Solana
                    txHash = await _solanaService.SendTransactionAsync(privateKeyBytes, request.ToAddress, request.Amount);
                    fee = await _solanaService.EstimateFeeAsync();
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
                    BlockchainNetwork = request.BlockchainNetwork,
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
                return new SendCryptoResponse(false, null, $"Transaction failed: {ex.Message}");
            }
            finally
            {
                // Explicitly zero memory of decrypted private key bytes
                Array.Clear(privateKeyBytes, 0, privateKeyBytes.Length);
            }
        }

        public Task<SwapResponse> SwapCryptoAsync(Guid userId, SwapRequest request)
        {
            // No real DEX integration exists yet. Previously this fabricated a random txHash and
            // persisted a "Confirmed" Transaction for a swap that never touched a blockchain — fake
            // financial data. Fail gracefully instead of lying to the client.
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

            var txs = (await _transactionRepository.FindAsync(
                t => (t.FromWalletId.HasValue && walletIds.Contains(t.FromWalletId.Value))
                    || (t.ToAddress != null && addresses.Contains(t.ToAddress)))).ToList();

            var total = txs.Count;
            var items = txs
                .OrderByDescending(t => t.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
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
