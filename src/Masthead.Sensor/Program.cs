using System.ComponentModel;
using System.ServiceProcess;

namespace Masthead.Sensor;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            switch (args.FirstOrDefault())
            {
                case "service":
                    ServiceBase.Run(new HeatService());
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
