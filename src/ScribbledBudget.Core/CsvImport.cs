using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ScribbledBudget.Core;

public record CsvRow(int Line, DateOnly Date, decimal Amount, string Payee, string Memo, string BankId);
public record CsvProblem(int Line, string Reason);
/// <param name="StatementBalance">Balance quoted in the file, when there is one. Negative for money owed.</param>
/// <param name="Type">What sort of account the layout belongs to, when the layout gives it away.</param>
public record CsvResult(List<CsvRow> Rows, List<CsvProblem> Problems, decimal? StatementBalance, AccountNumber? Number = null, AccountType? Type = null);

/// <summary>Reads statement exports by looking at column headings, so it copes with the main NZ banks' layouts.</summary>
public static partial class CsvImport
{
    static readonly string[] DateFormats =
        ["yyyy/M/d", "yyyy-M-d", "yyyyMMdd", "d/M/yyyy", "d-M-yyyy", "d/M/yy", "d MMM yyyy", "d-MMM-yyyy", "d MMM yy", "d-MMM-yy", "d MMMM yyyy"];

    static readonly string[] DateNames = ["date", "transaction date", "processed date", "date processed", "effective date", "effectivedate"];
    static readonly string[] AmountNames = ["amount", "transaction amount", "amount (nzd)", "nzd amount", "value"];
    static readonly string[] InNames = ["credit", "deposit", "deposits", "money in", "amount credit", "credit amount"];
    static readonly string[] OutNames = ["debit", "withdrawal", "withdrawals", "money out", "amount debit", "debit amount"];
    static readonly string[] PayeeNames = ["transactiondisplayname", "notes", "payee", "other party", "details", "description", "transaction details", "merchant", "op name", "memo/description", "narrative"];
    static readonly string[] MemoNames = ["transactiondescription", "memo", "description", "particulars", "code", "reference", "analysis code", "tran type", "type", "transaction type"];
    static readonly string[] IdNames = ["key", "unique id", "transaction id", "fitid", "id"];

    [GeneratedRegex(@"ledger balance\s*:?\s*\$?(-?[\d,]+\.\d{2})", RegexOptions.IgnoreCase)]
    private static partial Regex LedgerBalance();

    public static CsvResult Parse(string text)
    {
        var records = Read(text);
        var h = records.FindIndex(r => Find(r.Fields, DateNames) >= 0
            && (Find(r.Fields, AmountNames) >= 0 || Find(r.Fields, InNames) >= 0 || Find(r.Fields, OutNames) >= 0));
        if (h < 0)
            return new([], [new(1, "Couldn't find a heading row with a date and an amount column.")], null);

        var head = records[h].Fields;
        int date = Find(head, DateNames), amount = Find(head, AmountNames), cin = Find(head, InNames), cout = Find(head, OutNames),
            payee = Find(head, PayeeNames), id = Find(head, IdNames);
        var memos = MemoNames.Select(n => Find(head, [n])).Where(i => i >= 0 && i != payee).Distinct().ToArray();

        // Simplicity's two exports. A home loan file is written from the lender's side: a repayment is negative and interest positive.
        int balance = Find(head, ["balance"]), units = Find(head, ["units"]), price = Find(head, ["price"]);
        var loan = balance >= 0 && Find(head, ["pay"]) >= 0 && Find(head, ["int"]) >= 0;
        var fund = units >= 0 && price >= 0;
        if (loan || fund) memos = [.. memos.Where(i => !head[i].Trim().Equals("type", StringComparison.OrdinalIgnoreCase))]; // only says "homeLoan" or "default"
        (DateOnly Date, decimal Value)? latest = null;
        var held = 0m;

        var rows = new List<CsvRow>();
        var problems = new List<CsvProblem>();
        foreach (var (line, f) in records.Skip(h + 1))
        {
            if (f.All(string.IsNullOrWhiteSpace)) continue;
            string At(int i) => i >= 0 && i < f.Count ? f[i].Trim() : "";

            if (!DateOnly.TryParseExact(TimeOfDay().Replace(At(date), ""), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            { problems.Add(new(line, $"Date \"{At(date)}\" wasn't understood.")); continue; }

            decimal value;
            if (amount >= 0)
            {
                if (!TryMoney(At(amount), out value)) { problems.Add(new(line, $"Amount \"{At(amount)}\" wasn't understood.")); continue; }
            }
            else
            {
                decimal i = 0, o = 0;
                if ((At(cin) == "" && At(cout) == "") || (At(cin) != "" && !TryMoney(At(cin), out i)) || (At(cout) != "" && !TryMoney(At(cout), out o)))
                { problems.Add(new(line, "No usable amount.")); continue; }
                value = Math.Abs(i) - Math.Abs(o);
            }

            if (loan) value = -value;
            // Newest first in the file, so on a shared date the first row is the later one.
            if ((loan || fund) && (latest is null || d > latest.Value.Date) && TryExact(At(loan ? balance : price), out var v)) latest = (d, v);
            if (fund && TryExact(At(units), out var u)) held += u;

            var name = At(payee);
            var memo = string.Join(" ", memos.Select(At).Where(s => s != "" && !(loan && s == name)));
            if (name == "") (name, memo) = (memo == "" ? "Unknown" : memo, "");
            rows.Add(new(line, d, value, name, memo, At(id)));
        }

        var heading = string.Join("\n", records.Take(h).Select(r => string.Join(",", r.Fields)));
        var m = LedgerBalance().Match(heading);
        decimal? closing = m.Success && TryMoney(m.Groups[1].Value, out var bal) ? bal : latest is { } l ? Money.Round(loan ? -l.Value : held * l.Value) : null;
        return new(rows, problems, closing, AccountNumber.Find(heading), loan ? AccountType.Mortgage : fund ? AccountType.Investment : null);
    }

    [GeneratedRegex(@"[T ]\d{1,2}:\d{2}.*$")]
    private static partial Regex TimeOfDay();

    /// <summary>Unit counts and prices have more than two decimal places, so they mustn't be rounded to cents.</summary>
    static bool TryExact(string s, out decimal value) => decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out value);

    static int Find(IReadOnlyList<string> head, string[] names)
    {
        foreach (var n in names)
            for (var i = 0; i < head.Count; i++)
                if (string.Equals(head[i].Trim(), n, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    public static bool TryMoney(string s, out decimal value)
    {
        s = s.Trim().Replace("$", "").Replace("NZD", "", StringComparison.OrdinalIgnoreCase).Replace('\u2212', '-').Trim();
        var ok = decimal.TryParse(s, NumberStyles.Number | NumberStyles.AllowParentheses, CultureInfo.InvariantCulture, out value);
        value = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        return ok;
    }

    internal static List<(int Line, List<string> Fields)> Read(string text)
    {
        var result = new List<(int, List<string>)>();
        var fields = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        int line = 1, start = 1;
        text = text.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n');
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else { if (c == '\n') line++; cell.Append(c); }
            }
            else if (c == '"' && string.IsNullOrWhiteSpace(cell.ToString())) { cell.Clear(); quoted = true; }
            else if (c == ',') { fields.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n')
            {
                fields.Add(cell.ToString()); cell.Clear();
                result.Add((start, fields)); fields = [];
                start = ++line;
            }
            else cell.Append(c);
        }
        if (cell.Length > 0 || fields.Count > 0) { fields.Add(cell.ToString()); result.Add((start, fields)); }
        return result;
    }
}
