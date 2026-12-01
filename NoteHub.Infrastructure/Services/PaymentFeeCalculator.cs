namespace NoteHub.Infrastructure.Services;

public static class PaymentFeeCalculator
{
    public static decimal Calculate(decimal baseAmount, string feeType, decimal feeValue)
    {
        if (baseAmount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(baseAmount));
        }
        if (feeValue < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(feeValue));
        }

        var fee = feeType switch
        {
            "fixed" => feeValue,
            "percentage" when feeValue <= 100 => baseAmount * feeValue / 100m,
            "percentage" => throw new ArgumentOutOfRangeException(nameof(feeValue)),
            _ => throw new ArgumentException("Fee type must be fixed or percentage.", nameof(feeType))
        };
        return decimal.Round(fee, 2, MidpointRounding.AwayFromZero);
    }
}
