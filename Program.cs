namespace Yotube;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args is [("--verificar" or "--verificar-instagram") and var mode, var folder])
        {
            Verification.Run(folder, mode == "--verificar-instagram").GetAwaiter().GetResult();
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
