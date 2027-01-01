using System.ComponentModel;
using System.Windows.Forms;

namespace Masthead.Keys;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            switch (args.FirstOrDefault())
            {
                case "run":
                    using (var single = new Mutex(true, @"Local\Masthead.Keys", out bool first))
                    {
                        if (first)
                        {
                            using var listener = new Listener();
                            Application.Run();
                        }
                    }
                    return Setup.Done;
                case "install":
                    return Setup.Install(args.ElementAtOrDefault(1));
                case "uninstall":
                    return Setup.Uninstall();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
        {
            // Çıkış kodu yeter; nedenini ada yazar.
        }
        return Setup.Failed;
    }
}
