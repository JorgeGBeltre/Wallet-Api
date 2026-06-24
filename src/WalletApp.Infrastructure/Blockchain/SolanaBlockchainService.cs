using System;
using System.Threading.Tasks;
using Solnet.Rpc;
using Solnet.Rpc.Builders;
using Solnet.Wallet;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.Blockchain
{
    public class SolanaBlockchainService : ISolanaBlockchainService
    {
        private readonly IRpcClient _rpcClient;

        public SolanaBlockchainService()
        {
            // Using DevNet for server-side operations per plan
            _rpcClient = ClientFactory.GetClient(Cluster.DevNet);
        }

        public async Task<decimal> GetBalanceAsync(string publicKey)
        {
            var result = await _rpcClient.GetBalanceAsync(publicKey);
            if (result.WasSuccessful)
            {
                return (decimal)result.Result.Value / 1_000_000_000m; // lamports to SOL
            }
            return 0m;
        }

        public async Task<string> SendTransactionAsync(byte[] senderPrivateKey, string destinationAddress, decimal amountSol)
        {
            // 1. Reconstruct Keypair
            var wallet = new Wallet(senderPrivateKey);
            var account = wallet.Account;

            // 2. Get recent blockhash
            var blockHashResult = await _rpcClient.GetLatestBlockHashAsync();
            if (!blockHashResult.WasSuccessful)
            {
                throw new Exception("Failed to fetch recent blockhash from Solana network.");
            }

            // 3. Build Transaction
            ulong lamports = (ulong)(amountSol * 1_000_000_000m);
            var tx = new TransactionBuilder()
                .SetRecentBlockHash(blockHashResult.Result.Value.Blockhash)
                .SetFeePayer(account)
                .AddInstruction(Solnet.Programs.SystemProgram.Transfer(account, new PublicKey(destinationAddress), lamports))
                .Build(account);

            // 4. Broadcast
            var txResult = await _rpcClient.SendTransactionAsync(tx);
            if (!txResult.WasSuccessful)
            {
                throw new Exception($"Solana transaction failed: {txResult.Reason}");
            }

            return txResult.Result; // This is the transaction hash (signature)
        }
    }
}
