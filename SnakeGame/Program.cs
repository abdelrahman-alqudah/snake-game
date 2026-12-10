using SnakeGame.Diagnostics;
using SnakeGame.UI;

namespace SnakeGame;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Any(a => string.Equals(a, "--self-test", StringComparison.OrdinalIgnoreCase)))
        {
            return SelfTestRunner.RunAll();
        }

        ApplicationConfiguration.Initialize();

        bool smokeUi = args.Any(a => string.Equals(a, "--smoke-ui", StringComparison.OrdinalIgnoreCase));
        using var mainForm = new MainForm(smokeTestMode: smokeUi);
        Application.Run(mainForm);
        return 0;
    }
}
