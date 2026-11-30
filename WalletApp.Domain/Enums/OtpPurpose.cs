namespace WalletApp.Domain.Enums
{
    public enum OtpPurpose
    {
        AccountActivation,
        EmailVerification,
        PhoneVerification,
        PasswordReset,
        TransactionConfirm,
        Login2fa,
        MnemonicExport,
        AccountDeletion
    }
}
