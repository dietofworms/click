using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Click")]
[assembly: AssemblyDescription("Settings for the Redragon Impact Elite (M913) mouse")]
[assembly: AssemblyProduct("Click")]
[assembly: AssemblyVersion("1.3.0.0")]

namespace Click
{
    /// <summary>
    /// Start with no arguments for the real mouse, --demo for a pretend one, or
    /// --report FILE to write what the app sees to a file without showing a window.
    /// </summary>
    public static class App
    {
        public const string Version = "1.3";

        [STAThread]
        public static int Main(string[] arguments)
        {
            if (arguments.Length == 2 && arguments[0] == "--report")
            {
                File.WriteAllText(arguments[1], Report.Make(), Encoding.UTF8);
                return 0;
            }

            bool demo = arguments.Length == 1 && arguments[0] == "--demo";
            bool first;
            using (Mutex only = new Mutex(true, "Click window", out first))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (!first && !demo)
                {
                    MessageBox.Show("Click is already open.", "Click");
                    return 1;
                }
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    MessageBox.Show("Something went wrong in the app: " + e.Exception.Message, "Click");
                };
                Application.Run(new MainForm(demo));
                GC.KeepAlive(only);
            }
            return 0;
        }
    }
}
