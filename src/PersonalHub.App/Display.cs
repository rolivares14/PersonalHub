using Microsoft.UI.Xaml;
using PersonalHub.Core.Finance;
using PersonalHub.Core.Reminders;

namespace PersonalHub.App;

/// <summary>Formatting helpers used from x:Bind.</summary>
public static class Display
{
    public static string Date(DateOnly date) => date.ToString("ddd, MMM d");

    public static string ShortDate(DateOnly? date) => date?.ToString("MMM d") ?? "\u2014";

    public static string LongDay(DateOnly date) => date.ToString("dddd, MMMM d");

    public static string FullDate(DateOnly date) => date.ToString("dddd, MMMM d, yyyy");

    public static string When(DateOnly date, TimeOnly? time, ReminderRepeat repeat)
    {
        var text = date.ToString(date.Year == DateTime.Now.Year ? "ddd, MMM d" : "ddd, MMM d, yyyy");
        if (time is not null) text += $" at {time:t}";
        return repeat == ReminderRepeat.Never ? text : $"{text} \u00B7 Repeats {repeat.ToString().ToLowerInvariant()}";
    }

    public static Visibility VisibleIfAny(string text) => VisibleIf(text.Length > 0);

    public static string DayNumber(DateOnly date) => date.Day.ToString();

    public static string ShortWeekday(DateOnly date) => date.ToString("ddd");

    /// <summary>An unseen dot still takes its place, so the days line up.</summary>
    public static double DotOpacity(int count) => count > 0 ? 1 : 0;

    public static string DayAndMonth(DateOnly date) => date.ToString("MMM d");

    public static string LongDate(DateOnly? date) => date?.ToString("MMM d, yyyy") ?? "Not set";

    public static string DayAndMonth(DateTime moment) => moment.ToString("MMM d");

    public static string LongDate(DateTime moment) => moment.ToString("MMM d, yyyy");

    public static string DateAndTime(DateTime moment) => $"{moment:MMM d, yyyy} at {moment:t}";

    public static string DocumentDetail(string location, string tags) => tags.Length == 0 ? location : $"{location} \u00B7 {tags}";

    public static string Money(decimal amount) => amount.ToString("C2");

    public static string WholeMoney(decimal amount) => amount.ToString("C0");

    /// <summary>Income is shown with a plus sign and expenses with a minus; transfers are neither.</summary>
    public static string Signed(TransactionKind kind, decimal amount) => kind switch
    {
        TransactionKind.Income => $"+{amount:C2}",
        TransactionKind.Expense => $"\u2212{amount:C2}",
        _ => amount.ToString("C2"),
    };

    /// <summary>Prices of single units can need more than two decimals.</summary>
    public static string UnitPrice(decimal price) => decimal.Round(price, 2) == price ? price.ToString("C2") : price.ToString("C4");

    public static string Change(decimal amount) => amount > 0 ? $"+{amount:C2}" : amount < 0 ? $"\u2212{-amount:C2}" : Money(0);

    public static string Gain(decimal? gain) => gain is { } amount ? Change(amount) : "\u2014";

    public static string LongDateOrDash(DateOnly? date) => date is null ? "\u2014" : LongDate(date);

    public static string TradeDetail(string kind, decimal units, decimal price) => $"{kind} {Units(units)} at {UnitPrice(price)}";

    public static string Units(decimal units) => units.ToString("#,##0.########");

    public static string Month(DateOnly month) => month.ToString("MMMM yyyy");

    public static string DebtDetail(decimal? rate, decimal? borrowed)
    {
        var parts = new List<string>();
        if (rate is not null) parts.Add($"{rate:0.##}% a year");
        if (borrowed is not null) parts.Add($"{borrowed:C0} borrowed");
        return parts.Count == 0 ? "\u2014" : string.Join(", ", parts);
    }

    /// <summary>For things that matter less, such as finished tasks.</summary>
    public static double Faded(bool isFaded) => isFaded ? 0.6 : 1;

    public static double FadedIfNot(bool condition) => Faded(!condition);

    public static Visibility VisibleIfNone(int count) => VisibleIf(count == 0);

    public static Visibility VisibleIfNot(bool condition) => VisibleIf(!condition);

    public static string MilestoneDetail(double percent, DateOnly? due) => $"{Percent(percent)} \u00B7 {(due is null ? "no date" : $"due {LongDate(due)}")}";

    public static string EditName(string name) => $"Edit {name}";

    /// <summary>Sets folders in under the one they are inside. Very deep ones stop moving, so their names still fit.</summary>
    public static Thickness Indent(int depth) => new(Math.Min(depth, 5) * 14, 0, 0, 0);

    public static string Percent(double value) => $"{value:0}%";

    public static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;
}
