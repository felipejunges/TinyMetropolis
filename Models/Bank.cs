using System;
using System.Linq;

namespace TinyMetropolis.Models;

/// <summary>A term the bank offers, with its daily rates. Longer terms pay (and charge) more per day.</summary>
public sealed record BankTerm(int Days, double LoanRatePerDay, double InvestRatePerDay);

/// <summary>Tuning of the bank: fixed-term loans and fixed-term investments.</summary>
public static class BankRules
{
    /// <summary>Most the city can owe at once, over all its loans (principal still to pay).</summary>
    public const long MaxLoan = 50_000;

    public const long MinLoan = 1_000;
    public const long MinInvestment = 1_000;

    /// <summary>Withdrawing an investment before its end costs this share of the amount (interest already received is kept).</summary>
    public const double EarlyWithdrawalFee = 0.10;

    /// <summary>
    /// Offered terms. Loan rates stay above investment rates for every pair of terms, so borrowing
    /// to invest never pays.
    /// </summary>
    public static readonly BankTerm[] Terms =
    {
        new(30, 0.0020, 0.0010),
        new(60, 0.0021, 0.0011),
        new(90, 0.0022, 0.0012),
        new(120, 0.0023, 0.0014),
        new(180, 0.0024, 0.0016),
        new(360, 0.0025, 0.0018),
    };

    public static BankTerm? Term(int days) => Terms.FirstOrDefault(t => t.Days == days);

    /// <summary>Total interest of a loan over its whole term (flat: on the amount borrowed).</summary>
    public static long LoanInterest(long amount, BankTerm term) => (long)Math.Ceiling(amount * term.LoanRatePerDay * term.Days);

    /// <summary>Total interest of an investment held to its end.</summary>
    public static long InvestInterest(long amount, BankTerm term) => (long)Math.Floor(amount * term.InvestRatePerDay * term.Days);

    public static long EarlyFee(long amount) => (long)Math.Ceiling(amount * EarlyWithdrawalFee);

    /// <summary>Even share of what is left over the days left (the last day takes the rest).</summary>
    public static long Share(long left, int daysLeft) => daysLeft <= 1 ? left : (left + daysLeft - 1) / daysLeft;
}

/// <summary>
/// A loan: the city pays principal + interest in equal daily installments at midnight.
/// Paying it off early costs only the principal still owed; the remaining interest is waived.
/// Saved as is (see <see cref="SaveData.Loans"/>).
/// </summary>
public sealed class BankLoan
{
    public int Id { get; set; }
    public long Amount { get; set; }
    public int Days { get; set; }
    /// <summary>Rate fixed when the loan was taken (tuning changes don't touch running loans).</summary>
    public double RatePerDay { get; set; }
    public long PrincipalLeft { get; set; }
    public long InterestLeft { get; set; }
    public int DaysLeft { get; set; }

    public long NextPrincipal => BankRules.Share(PrincipalLeft, DaysLeft);
    public long NextInterest => BankRules.Share(InterestLeft, DaysLeft);
    public long NextPayment => NextPrincipal + NextInterest;
}

/// <summary>
/// An investment: earns interest every day at midnight and returns the amount on its last day.
/// Withdrawing earlier costs <see cref="BankRules.EarlyWithdrawalFee"/>. Saved as is (see <see cref="SaveData.Deposits"/>).
/// </summary>
public sealed class BankDeposit
{
    public int Id { get; set; }
    public long Amount { get; set; }
    public int Days { get; set; }
    public double RatePerDay { get; set; }
    public long InterestLeft { get; set; }
    public int DaysLeft { get; set; }

    public long NextInterest => BankRules.Share(InterestLeft, DaysLeft);
    public long EarlyFee => BankRules.EarlyFee(Amount);
}
