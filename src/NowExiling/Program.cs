using NowExiling;

using var mutex = new Mutex(true, "now-exiling", out var first);
if (!first) return;

Application.SetHighDpiMode(HighDpiMode.SystemAware);
Application.EnableVisualStyles();
Application.SetCompatibleTextRenderingDefault(false);
Application.Run(new TrayApp());
