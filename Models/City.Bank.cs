using System;
using System.Collections.Generic;
using System.Linq;

namespace TinyMetropolis.Models;

/// <summary>
/// Bank: any number of fixed-term loans (up to <see cref="BankRules.MaxLoan"/> owed in all), paid in daily
/// installments, and fixed-term investments that pay interest daily and return the amount at the end.
/// Everything is settled at midnight in <see cref="SettleBank"/>. Tuning: <see cref="BankRules"/>.
/// </summary>
public sealed partial class City
{
    private readonly List<BankLoan> _loans = new();
    private readonly List<BankDeposit> _deposits = new();
    private int _nextBankId = 1;

    public IReadOnlyList<BankLoan> Loans => _loans;
    public IReadOnlyList<BankDeposit> Deposits => _deposits;

    /// <summary>Principal still owed, over all loans.</summary>
    public long Loan => _loans.Sum(l => l.PrincipalLeft);

    /// <summary>Money in investments.</summary>
    public long Invested => _deposits.Sum(d => d.Amount);

    public long LastLoanInterest { get; private set; }
    public long LastInvestmentInterest { get; private set; }
    public long TotalInterestPaid { get; private set; }
    public long TotalInterestEarned { get; private set; }

    /// <summary>What tonight's installments will cost, interest only / principal only.</summary>
    public long DailyLoanInterest => _loans.Sum(l => l.NextInterest);
    public long DailyLoanPrincipal => _loans.Sum(l => l.NextPrincipal);
    public long DailyLoanPayment => DailyLoanInterest + DailyLoanPrincipal;
    public long DailyInvestmentInterest => _deposits.Sum(d => d.NextInterest);
    /// <summary>Investments that end tonight (their amount comes back).</summary>
    public long MaturingTonight => _deposits.Where(d => d.DaysLeft <= 1).Sum(d => d.Amount);

    public long NetWorth => Money + Invested - Loan;

    public long CreditLimit => BankRules.MaxLoan;
    public long AvailableCredit => Math.Max(0, CreditLimit - Loan);

    private void ClearBank()
    {
        _loans.Clear();
        _deposits.Clear();
        _nextBankId = 1;
        TotalInterestPaid = 0;
        TotalInterestEarned = 0;
        LastLoanInterest = 0;
        LastInvestmentInterest = 0;
    }

    // ------------------------------------------------------------------ loans

    public string? CheckLoan(long amount, int days)
    {
        if (BankRules.Term(days) == null) return "Choose a term";
        if (amount <= 0) return "Enter an amount";
        if (amount < BankRules.MinLoan) return $"Minimum loan is ${BankRules.MinLoan:N0}";
        if (amount > AvailableCredit)
            return AvailableCredit == 0
                ? $"You already owe the limit of ${CreditLimit:N0}"
                : $"The bank only lends you up to ${AvailableCredit:N0} more";
        return null;
    }

    public bool TryTakeLoan(long amount, int days, out string? error)
    {
        error = CheckLoan(amount, days);
        if (error != null) return false;
        var term = BankRules.Term(days)!;
        _loans.Add(new BankLoan
        {
            Id = _nextBankId++,
            Amount = amount,
            Days = days,
            RatePerDay = term.LoanRatePerDay,
            PrincipalLeft = amount,
            InterestLeft = BankRules.LoanInterest(amount, term),
            DaysLeft = days
        });
        Cash(FinanceCategory.Borrowed, amount);
        RaiseChanged();
        return true;
    }

    public BankLoan? FindLoan(int id) => _loans.FirstOrDefault(l => l.Id == id);

    /// <summary>Paying off costs the principal still owed; the interest left is waived.</summary>
    public string? CheckPayOff(int id)
    {
        if (FindLoan(id) is not { } loan) return "No such loan";
        if (loan.PrincipalLeft > Money) return $"Not enough cash (need ${loan.PrincipalLeft:N0})";
        return null;
    }

    public bool TryPayOff(int id, out string? error)
    {
        error = CheckPayOff(id);
        if (error != null) return false;
        var loan = FindLoan(id)!;
        Cash(FinanceCategory.Repaid, -loan.PrincipalLeft);
        _loans.Remove(loan);
        RaiseChanged();
        return true;
    }

    // ------------------------------------------------------------ investments

    public string? CheckInvest(long amount, int days)
    {
        if (BankRules.Term(days) == null) return "Choose a term";
        if (amount < BankRules.MinInvestment) return $"Minimum investment is ${BankRules.MinInvestment:N0}";
        if (amount > Money) return "Not enough cash";
        return null;
    }

    public bool TryInvest(long amount, int days, out string? error)
    {
        error = CheckInvest(amount, days);
        if (error != null) return false;
        var term = BankRules.Term(days)!;
        Cash(FinanceCategory.Invested, -amount);
        _deposits.Add(new BankDeposit
        {
            Id = _nextBankId++,
            Amount = amount,
            Days = days,
            RatePerDay = term.InvestRatePerDay,
            InterestLeft = BankRules.InvestInterest(amount, term),
            DaysLeft = days
        });
        RaiseChanged();
        return true;
    }

    public BankDeposit? FindDeposit(int id) => _deposits.FirstOrDefault(d => d.Id == id);

    /// <summary>Early withdrawal: the amount comes back minus <see cref="BankDeposit.EarlyFee"/>; interest received is kept.</summary>
    public bool TryWithdraw(int id, out string? error)
    {
        error = null;
        if (FindDeposit(id) is not { } deposit)
        {
            error = "No such investment";
            return false;
        }

        Cash(FinanceCategory.Withdrawn, deposit.Amount);
        Cash(FinanceCategory.BankFees, -deposit.EarlyFee);
        _deposits.Remove(deposit);
        RaiseChanged();
        return true;
    }

    // ------------------------------------------------------------- settlement

    /// <summary>Midnight: loan installments, investment interest, and investments that reach their end.</summary>
    private void SettleBank()
    {
        long interestPaid = 0, interestEarned = 0;

        foreach (var loan in _loans.ToList())
        {
            var principal = loan.NextPrincipal;
            var interest = loan.NextInterest;
            loan.PrincipalLeft -= principal;
            loan.InterestLeft -= interest;
            loan.DaysLeft--;
            Cash(FinanceCategory.Repaid, -principal);
            Cash(FinanceCategory.LoanInterest, -interest);
            interestPaid += interest;
            if (loan.DaysLeft > 0) continue;
            _loans.Remove(loan);
            RaiseMessage($"🏦 Loan of ${loan.Amount:N0} ({loan.Days} days) is fully paid.");
        }

        foreach (var deposit in _deposits.ToList())
        {
            var interest = deposit.NextInterest;
            deposit.InterestLeft -= interest;
            deposit.DaysLeft--;
            Cash(FinanceCategory.InvestmentInterest, interest);
            interestEarned += interest;
            if (deposit.DaysLeft > 0) continue;
            Cash(FinanceCategory.Withdrawn, deposit.Amount);
            _deposits.Remove(deposit);
            RaiseMessage($"🏦 Investment of ${deposit.Amount:N0} ({deposit.Days} days) ended: the money is back in cash.");
        }

        LastLoanInterest = interestPaid;
        LastInvestmentInterest = interestEarned;
        TotalInterestPaid += interestPaid;
        TotalInterestEarned += interestEarned;
    }

    // ----------------------------------------------------------------- saving

    /// <summary>Old saves had one open loan and one investment: they become a 90-day loan and a 30-day investment, starting now.</summary>
    public const int OldLoanDays = 90, OldInvestmentDays = 30;

    private void RestoreBank(SaveData data)
    {
        TotalInterestPaid = data.TotalInterestPaid;
        TotalInterestEarned = data.TotalInterestEarned;

        if (data.Loans != null || data.Deposits != null)
        {
            foreach (var l in data.Loans ?? new List<BankLoan>())
                if (l.DaysLeft > 0 && l.PrincipalLeft + l.InterestLeft > 0)
                    _loans.Add(l);
            foreach (var d in data.Deposits ?? new List<BankDeposit>())
                if (d.DaysLeft > 0 && d.Amount > 0)
                    _deposits.Add(d);
        }
        else
        {
            if (data.Loan > 0)
            {
                var term = BankRules.Term(OldLoanDays)!;
                _loans.Add(new BankLoan
                {
                    Amount = data.Loan, Days = term.Days, RatePerDay = term.LoanRatePerDay,
                    PrincipalLeft = data.Loan, InterestLeft = BankRules.LoanInterest(data.Loan, term), DaysLeft = term.Days
                });
            }

            if (data.Invested > 0)
            {
                var term = BankRules.Term(OldInvestmentDays)!;
                _deposits.Add(new BankDeposit
                {
                    Amount = data.Invested, Days = term.Days, RatePerDay = term.InvestRatePerDay,
                    InterestLeft = BankRules.InvestInterest(data.Invested, term), DaysLeft = term.Days
                });
            }

            if (data.Loan > 0 || data.Invested > 0)
                RaiseMessage($"🏦 The bank now works with terms: your loan became a {OldLoanDays}-day loan paid daily, " +
                             $"your investment a {OldInvestmentDays}-day investment.");
        }

        // Ids: keep the saved ones when they are valid and unique, else number them again.
        var all = _loans.Select(l => l.Id).Concat(_deposits.Select(d => d.Id)).ToList();
        if (all.Any(id => id <= 0) || all.Distinct().Count() != all.Count)
        {
            var id = 1;
            foreach (var l in _loans) l.Id = id++;
            foreach (var d in _deposits) d.Id = id++;
        }

        _nextBankId = all.Count == 0 ? 1 : _loans.Select(l => l.Id).Concat(_deposits.Select(d => d.Id)).Max() + 1;
    }
}
