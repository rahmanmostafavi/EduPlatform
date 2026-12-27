namespace EduPlatform.Tools.AdminBootstrap;

public static class BootstrapPasswordInput
{
    public static string ReadFromConsole()
    {
        if (Console.IsInputRedirected)
            throw new InvalidOperationException(
                "Administrator password input requires an interactive terminal; redirected input is not supported.");

        try
        {
            return ReadHidden(() => Console.ReadKey(intercept: true), Console.Out);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException(
                "Unable to read the administrator password securely. Run this command in an interactive terminal.",
                exception);
        }
    }

    public static string ReadHidden(Func<ConsoleKeyInfo> readKey, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(readKey);
        ArgumentNullException.ThrowIfNull(output);

        var value = new System.Text.StringBuilder();
        while (true)
        {
            var key = readKey();
            if (key.Key == ConsoleKey.Enter)
            {
                output.WriteLine();
                return value.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (value.Length > 0)
                    value.Length--;
                continue;
            }

            if (!char.IsControl(key.KeyChar))
                value.Append(key.KeyChar);
        }
    }

    public static void Validate(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length is < 16 or > 256)
            throw new ArgumentException(
                "Administrator password must contain 16-256 characters.",
                nameof(password));
    }
}
