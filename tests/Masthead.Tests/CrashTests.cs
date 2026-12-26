using Masthead.Core.Diagnostics;

namespace Masthead.Tests;

public class CrashTests
{
    private static readonly Version Windows = new(10, 0, 26300, 0);

    private static Exception Thrown(Action action) => Record.Exception(action)!;

    [Fact]
    public void Report_has_no_messages_or_paths()
    {
        const string secret = @"C:\Users\ornekkisi\gizli-belge.txt";
        var error = Thrown(() =>
        {
            try
            {
                File.ReadAllText(secret);
            }
            catch (Exception e)
            {
                throw new InvalidOperationException("kopyalanan yazı", e);
            }
        });
        var report = CrashReport.Create(error, "1.0.0+abc", Windows);
        string all = report.Title + report.Text + Uri.UnescapeDataString(report.Address.AbsoluteUri);
        Assert.Contains("InvalidOperationException", report.Title, StringComparison.Ordinal);
        Assert.Contains(nameof(Report_has_no_messages_or_paths), report.Text, StringComparison.Ordinal);
        Assert.Contains("Exception 0x", report.Text, StringComparison.Ordinal);
        foreach (string part in new[] { "ornekkisi", "gizli-belge", "kopyalanan", @":\", ".cs", Environment.UserName })
            Assert.DoesNotContain(part, all, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Long_report_still_fits_in_an_address()
    {
        static void Deep(int n)
        {
            if (n == 0)
                throw new NotSupportedException();
            Deep(n - 1);
        }
        var report = CrashReport.Create(Thrown(() => Deep(200)), "1.0.0", Windows);
        Assert.InRange(report.Address.AbsoluteUri.Length, 500, CrashReport.MaxAddress);
        Assert.Equal("Crash: NotSupportedException", CrashReport.Create(new AggregateException(new NotSupportedException()), "1", Windows).Title);
    }

    [Fact]
    public void Saved_report_is_read_back_and_a_broken_one_is_ignored()
    {
        var report = CrashReport.Create(Thrown(() => throw new TimeoutException()), "1.0.0", Windows);
        Assert.Equal(report, CrashReport.Parse(report.Serialize()));
        Assert.Null(CrashReport.Parse(""));
        Assert.Null(CrashReport.Parse("yalnızca başlık"));
        Assert.Null(CrashReport.Parse("a\n" + new string('x', 5000)));
    }
}
