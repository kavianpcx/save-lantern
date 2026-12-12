namespace SaveLantern;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        using var form = new EditorForm();
        if (args is ["--smoke", var fixture])
        {
            int result = 1;
            var log = Path.Combine(Path.GetTempPath(), "SaveLantern-smoke.log");
            form.Shown += (_, _) => form.BeginInvoke(new Action(() =>
            {
                try
                {
                    form.Smoke(fixture);
                    File.WriteAllText(log, "PASS: native drop handler/likely fields/edit/validate/save/reopen and title bar controls.");
                    result = 0;
                }
                catch (Exception ex) { File.WriteAllText(log, ex.ToString()); }
                finally { if (!form.IsDisposed) form.Close(); }
            }));
            Application.Run(form);
            return result;
        }
        if (args is [var path])
            form.Shown += (_, _) => form.TryOpenFile(path);
        Application.Run(form);
        return 0;
    }
}
