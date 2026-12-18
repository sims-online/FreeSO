using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Android.Text;
using Android.Views;
using Android.Widget;
using FSO.Client;
using FSO.Common;
using FSO.Common.Utils;
using FSO.Common.Utils.Interop;
using FSO.LotView;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using System.IO.Compression;
using System.Reflection;

namespace FSO.Android
{
    /// <summary>
    /// sims-online: Android entry point. Unpacks the game's own content from the APK, then starts
    /// the same TSOGame as the desktop clients in touch mode (the in-game installer downloads TSO).
    /// </summary>
    [Activity(Label = "Sims Online",
        MainLauncher = true,
        Icon = "@mipmap/appicon",
        Theme = "@android:style/Theme.NoTitleBar.Fullscreen",
        ScreenOrientation = ScreenOrientation.SensorLandscape)]
    public class MainActivity : Activity
    {
        internal static string CrashFile => Path.Combine(Application.Context.FilesDir.AbsolutePath, "crash.txt");
        private TextView Status;

        protected override void OnCreate(Bundle bundle)
        {
            base.OnCreate(bundle);
            Window.AddFlags(WindowManagerFlags.Fullscreen | WindowManagerFlags.KeepScreenOn);
            GameActivity.HookCrashes();

            Status = new TextView(this) { Text = "Sims Online", TextSize = 18, Gravity = GravityFlags.Center };
            Status.SetPadding(40, 40, 40, 40);
            SetContentView(Status);

            if (File.Exists(CrashFile))
            {
                var text = File.ReadAllText(CrashFile);
                File.Delete(CrashFile);
                ShowCrash(text);
            }
            else
            {
                Prepare();
            }
        }

        private void ShowCrash(string text)
        {
            var scroll = new ScrollView(this);
            var view = new TextView(this) { Text = text, TextSize = 11 };
            view.SetTextIsSelectable(true);
            view.SetPadding(30, 30, 30, 30);
            scroll.AddView(view);

            new AlertDialog.Builder(this)
                .SetTitle("Игра упала в прошлый раз — пришлите это администратору")
                .SetView(scroll)
                .SetNeutralButton("Копировать", (s, e) =>
                {
                    var clip = (global::Android.Content.ClipboardManager)GetSystemService(ClipboardService);
                    clip.PrimaryClip = ClipData.NewPlainText("FreeSO crash", text);
                    Toast.MakeText(this, "Скопировано", ToastLength.Short).Show();
                    Prepare();
                })
                .SetPositiveButton("Продолжить", (s, e) => Prepare())
                .SetCancelable(false)
                .Show();
        }

        internal static void WriteCrash(string text)
        {
            try
            {
                File.WriteAllText(CrashFile, $"{DateTime.Now:u} {Build.Manufacturer} {Build.Model} Android {Build.VERSION.Release}\n\n{text}");
            }
            catch { }
        }

        private void Prepare()
        {
            Status.Text = "Подготовка игры… (при первом запуске — около минуты)";
            Task.Run(() =>
            {
                try
                {
                    var root = Path.Combine(FilesDir.AbsolutePath, "fso");
                    ExtractContent(root);
                    RunOnUiThread(() =>
                    {
                        // MonoGame expects the game to be created in its activity's OnCreate.
                        StartActivity(new Intent(this, typeof(GameActivity)));
                        Finish();
                    });
                }
                catch (Exception e)
                {
                    WriteCrash(e.ToString());
                    RunOnUiThread(() => ShowCrash(e.ToString()));
                }
            });
        }

        /// <summary>
        /// Unpacks Assets/content.zip (Content/ + version.json) once per installed APK build.
        /// </summary>
        private void ExtractContent(string root)
        {
            var info = PackageManager.GetPackageInfo(PackageName, 0);
            var stamp = info.LastUpdateTime.ToString();
            var stampFile = Path.Combine(root, ".content-stamp");
            if (File.Exists(stampFile) && File.ReadAllText(stampFile) == stamp) return;

            var content = Path.Combine(root, "Content");
            if (Directory.Exists(content)) Directory.Delete(content, true);
            Directory.CreateDirectory(root);

            using (var asset = Assets.Open("content.zip"))
            using (var zip = new ZipArchive(asset, ZipArchiveMode.Read))
            {
                int i = 0, total = zip.Entries.Count;
                foreach (var entry in zip.Entries)
                {
                    var dest = Path.GetFullPath(Path.Combine(root, entry.FullName));
                    if (!dest.StartsWith(root + "/")) continue;
                    if (entry.FullName.EndsWith("/")) { Directory.CreateDirectory(dest); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    entry.ExtractToFile(dest, true);
                    if (++i % 200 == 0)
                    {
                        var pct = i * 100 / total;
                        RunOnUiThread(() => Status.Text = $"Распаковка ресурсов игры… {pct}%");
                    }
                }
            }
            File.WriteAllText(stampFile, stamp);
        }
    }

    /// <summary>
    /// The game itself. Created only after MainActivity has unpacked the content.
    /// </summary>
    [Activity(Label = "Sims Online",
        Theme = "@android:style/Theme.NoTitleBar.Fullscreen",
        AlwaysRetainTaskState = true,
        LaunchMode = LaunchMode.SingleTask,
        ScreenOrientation = ScreenOrientation.SensorLandscape,
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden |
                               ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode)]
    public class GameActivity : Microsoft.Xna.Framework.AndroidGameActivity
    {
        private static bool Started;
        private static bool Hooked;

        internal static void HookCrashes()
        {
            if (Hooked) return;
            Hooked = true;
            AppDomain.CurrentDomain.UnhandledException += (s, e) => MainActivity.WriteCrash(e.ExceptionObject?.ToString());
            AndroidEnvironment.UnhandledExceptionRaiser += (s, e) => MainActivity.WriteCrash(e.Exception?.ToString());
            Console.SetOut(new LogcatWriter());
            Console.SetError(new LogcatWriter());
        }

        public override bool DispatchTouchEvent(MotionEvent e)
        {
            if (e.ActionMasked == MotionEventActions.Down)
            {
                try
                {
                    var g = GameFacade.Game;
                    var pp = g?.GraphicsDevice?.PresentationParameters;
                    global::Android.Util.Log.Info("FreeSO", $"touch: raw={e.GetX():0}x{e.GetY():0} " +
                        $"panel={Microsoft.Xna.Framework.Input.Touch.TouchPanel.DisplayWidth}x{Microsoft.Xna.Framework.Input.Touch.TouchPanel.DisplayHeight} " +
                        $"backbuffer={pp?.BackBufferWidth}x{pp?.BackBufferHeight} viewport={g?.GraphicsDevice?.Viewport.Width}x{g?.GraphicsDevice?.Viewport.Height} " +
                        $"client={g?.Window.ClientBounds} dpi={FSOEnvironment.DPIScaleFactor} gfx={GlobalSettings.Default.GraphicsWidth}x{GlobalSettings.Default.GraphicsHeight} " +
                        $"view={(Window.DecorView.Width)}x{(Window.DecorView.Height)}");
                }
                catch (Exception ex) { global::Android.Util.Log.Info("FreeSO", "touch log failed: " + ex.Message); }
            }
            return base.DispatchTouchEvent(e);
        }

        /// <summary>
        /// Immersive fullscreen: hide status/navigation bars and the tablet taskbar. Otherwise MonoGame
        /// letterboxes the back buffer around the taskbar and touches land off-target.
        /// </summary>
        private void HideSystemBars()
        {
            try { HideSystemBarsCore(); }
            catch (Exception e) { global::Android.Util.Log.Warn("FreeSO", "hide system bars: " + e.Message); }
        }

        private void HideSystemBarsCore()
        {
            if (Window.PeekDecorView() == null) return; // not created yet; OnWindowFocusChanged retries
            if (Build.VERSION.SdkInt >= BuildVersionCodes.P)
                Window.Attributes.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;
            if (Build.VERSION.SdkInt >= BuildVersionCodes.R)
            {
                Window.SetDecorFitsSystemWindows(false);
                var c = Window.InsetsController;
                if (c != null)
                {
                    c.Hide(WindowInsets.Type.SystemBars());
                    c.SystemBarsBehavior = (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
                }
            }
            else
            {
#pragma warning disable CA1422
                Window.DecorView.SystemUiVisibility = (StatusBarVisibility)(SystemUiFlags.ImmersiveSticky | SystemUiFlags.Fullscreen |
                    SystemUiFlags.HideNavigation | SystemUiFlags.LayoutFullscreen | SystemUiFlags.LayoutHideNavigation | SystemUiFlags.LayoutStable);
#pragma warning restore CA1422
            }
        }

        public override void OnWindowFocusChanged(bool hasFocus)
        {
            base.OnWindowFocusChanged(hasFocus);
            if (hasFocus) HideSystemBars();
        }

        protected override void OnCreate(Bundle bundle)
        {
            base.OnCreate(bundle);
            Window.AddFlags(WindowManagerFlags.Fullscreen | WindowManagerFlags.KeepScreenOn);
            HookCrashes();
            if (Started) return;
            try
            {
                RunGame(Path.Combine(FilesDir.AbsolutePath, "fso"));
            }
            catch (Exception e)
            {
                MainActivity.WriteCrash(e.ToString());
                throw;
            }
        }

        /// <summary>
        /// Keeps the UI off the rounded corners and the camera cutout (the world still fills the screen).
        /// Symmetric left/right, since landscape can flip 180 degrees and move the cutout to the other side.
        /// </summary>
        private void SetUIInsets(int width, int height)
        {
            int side = (int)(width * 0.02f), bottom = (int)(height * 0.015f), top = 0;
            try
            {
                if (Build.VERSION.SdkInt >= BuildVersionCodes.R)
                {
                    var insets = WindowManager.MaximumWindowMetrics.WindowInsets;
                    var cut = insets.DisplayCutout;
                    if (cut != null)
                    {
                        side = Math.Max(side, Math.Max(cut.SafeInsetLeft, cut.SafeInsetRight));
                        bottom = Math.Max(bottom, cut.SafeInsetBottom);
                        top = Math.Max(top, cut.SafeInsetTop);
                    }
                    if (Build.VERSION.SdkInt >= BuildVersionCodes.S)
                    {
                        int radius = 0;
                        foreach (var pos in new[] { RoundedCornerPosition.TopLeft, RoundedCornerPosition.TopRight,
                            RoundedCornerPosition.BottomLeft, RoundedCornerPosition.BottomRight })
                            radius = Math.Max(radius, insets.GetRoundedCorner((int)pos)?.Radius ?? 0);
                        // a UI corner placed this far in clears a corner arc of this radius
                        side = Math.Max(side, (int)(radius * 0.45f));
                        bottom = Math.Max(bottom, (int)(radius * 0.3f));
                    }
                }
            }
            catch (Exception e) { global::Android.Util.Log.Warn("FreeSO", "insets: " + e.Message); }
            FSOEnvironment.UIInsetLeft = FSOEnvironment.UIInsetRight = side;
            FSOEnvironment.UIInsetBottom = bottom;
            FSOEnvironment.UIInsetTop = top;
            global::Android.Util.Log.Info("FreeSO", $"ui insets: side={side} top={top} bottom={bottom} screen={width}x{height}");
        }

        private void RunGame(string root)
        {
            Started = true;
            Directory.SetCurrentDirectory(root); // version.json and relative Content/ paths

            FSO.Files.ImageLoaderHelpers.BitmapFunction = BitmapReader;
            FSO.Files.ImageLoaderHelpers.SavePNGFunc = SavePNG;

            // UI scale: aim for at least ~1024x600 virtual pixels on the long/short side
            var metrics = Resources.DisplayMetrics;
            var width = Math.Max(metrics.WidthPixels, metrics.HeightPixels);
            var height = Math.Min(metrics.WidthPixels, metrics.HeightPixels);
            var scale = Math.Max(1f, Math.Min(width / 1024f, height / 600f));
            scale = MathF.Floor(scale * 4) / 4;
            NativeWindow.GetDisplayInfo = (ptr) => new FSODisplayInfo(scale, 60);
            SetUIInsets(width, height);

            var tsoDir = Path.Combine(root, "TSO", "TSOClient") + "/";
            FSOEnvironment.ContentDir = "Content/";
            FSOEnvironment.GFXContentDir = "Content/OGL/"; // desktop GL shaders: MonoGame GLSL runs on GLES 3; the "iOS" set is outdated
            FSOEnvironment.UserDir = root;
            FSOEnvironment.Linux = true;
            FSOEnvironment.DirectX = false;
            FSOEnvironment.SoftwareKeyboard = true;
            FSOEnvironment.SoftwareDepth = true;
            FSOEnvironment.UseMRT = false;
            FSOEnvironment.GLVer = 3;
            FSOEnvironment.Enable3D = true;
            FSOEnvironment.EnableNPOTMip = false;
            FSOEnvironment.TexCompress = false;
            FSOEnvironment.TexCompressSupport = false;
            FSOEnvironment.MSAASupport = false;
            FSOEnvironment.GameThread = Thread.CurrentThread;
            FSOEnvironment.MissingTSO = !File.Exists(Path.Combine(tsoDir, "tuning.dat"));
            FSOEnvironment.TextInputPrompt = PromptText;
            FSOEnvironment.CreateContentManager = (services) => new FileContentManager(services);
            FSOEnvironment.NoMinMaxBlend = true;
            // {0} = the server's version; the release workflow attaches the APK as sims-online-android-<tag>.apk
            FSOEnvironment.AppDownloadUrl = "https://github.com/sims-online/FreeSO/releases/download/{0}/sims-online-android-{0}.apk";
            FSO.Server.Clients.Framework.AbstractRegulator.DebugLog = (msg) => global::Android.Util.Log.Info("FreeSO", msg);
            FSOEnvironment.OpenUrl = (url) => RunOnUiThread(() =>
            {
                try { StartActivity(new Intent(Intent.ActionView, global::Android.Net.Uri.Parse(url))); }
                catch (Exception e) { global::Android.Util.Log.Warn("FreeSO", "open url: " + e.Message); }
            });
            FSOEnvironment.BackgroundDownload = new BackgroundDownload(this);
            FSO.Files.ImageLoader.UseSoftLoad = false;
            AssemblyUtils.Entry = typeof(TSOGame).Assembly;

            var set = GlobalSettings.Default;
            set.StartupPath = tsoDir;
            set.Windowed = false;
            set.DPIAuto = true;
            set.CityShadows = false;
            set.AntiAlias = 0;
            set.TargetRefreshRate = 60;
            set.DirectionalLight3D = false;
            if (set.LanguageCode == 0) set.LanguageCode = 1;
            FSO.Files.Formats.IFF.Chunks.STR.DefaultLangCode = (FSO.Files.Formats.IFF.Chunks.STRLangCode)set.LanguageCode;
            set.ClientVersion = FSOVersionInfo.Current.id;

            GameFacade.DirectX = false;
            World.DirectX = false;
            var game = new TSOGame();
            game.Components.Add(new Heartbeat(game));
            SetContentView((View)game.Services.GetService(typeof(View)));
            HideSystemBars();
            game.Run();
        }

        /// <summary>
        /// Text entry for touch mode: a native dialog with the system keyboard.
        /// </summary>
        private void PromptText(string current, bool password, bool singleLine, Action<string, bool> done)
        {
            RunOnUiThread(() =>
            {
                var edit = new EditText(this) { Text = current ?? "" };
                edit.InputType = password
                    ? InputTypes.ClassText | InputTypes.TextVariationPassword
                    : InputTypes.ClassText | (singleLine ? 0 : InputTypes.TextFlagMultiLine);
                if (singleLine) edit.SetSingleLine(true);
                // SetSingleLine replaces the transformation method, so mask passwords after it
                if (password) edit.TransformationMethod = global::Android.Text.Method.PasswordTransformationMethod.Instance;
                edit.SetSelection(edit.Text.Length);

                var builder = new AlertDialog.Builder(this)
                    .SetView(edit)
                    .SetPositiveButton("Готово", (s, e) => done(edit.Text, false))
                    .SetNegativeButton("Отмена", (s, e) => done(null, false));
                if (singleLine) builder.SetNeutralButton("Отправить ↵", (s, e) => done(edit.Text, true));

                var dialog = builder.Create();
                dialog.Window?.SetSoftInputMode(SoftInput.StateAlwaysVisible);
                dialog.Show();
                edit.RequestFocus();
            });
        }

        private static Tuple<byte[], int, int> BitmapReader(Stream str)
        {
            using var image = Image.Load<Rgba32>(str);
            var data = new byte[image.Width * image.Height * 4];
            image.CopyPixelDataTo(data);
            return new Tuple<byte[], int, int>(data, image.Width, image.Height);
        }

        private static void SavePNG(byte[] data, int width, int height, Stream str)
        {
            using var image = Image.LoadPixelData<Rgba32>(data, width, height);
            image.Save(str, new PngEncoder());
        }
    }

    /// <summary>Loads .xnb content from the unpacked files (relative to the current directory), not from APK assets.</summary>
    internal class FileContentManager : Microsoft.Xna.Framework.Content.ContentManager
    {
        public FileContentManager(IServiceProvider services) : base(services) { }
        protected override Stream OpenStream(string assetName)
        {
            var path = Path.GetFullPath(Path.Combine(RootDirectory, assetName + ".xnb"));
            // a few shaders have no GLES2 ("...iOS") variant: fall back to the plain one
            if (!File.Exists(path) && assetName.EndsWith("iOS"))
            {
                var plain = Path.GetFullPath(Path.Combine(RootDirectory, assetName[..^3] + ".xnb"));
                if (File.Exists(plain)) path = plain;
            }
            try
            {
                return File.OpenRead(path);
            }
            catch (Exception e)
            {
                throw new Microsoft.Xna.Framework.Content.ContentLoadException("Could not load " + path, e);
            }
        }
    }

    /// <summary>Sends Console output (FreeSO's own log) to logcat, tag FreeSO.</summary>
    internal class LogcatWriter : TextWriter
    {
        private readonly System.Text.StringBuilder Line = new();
        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;
        public override void Write(char value)
        {
            lock (Line)
            {
                if (value == '\n') { global::Android.Util.Log.Info("FreeSO", Line.ToString()); Line.Clear(); }
                else if (value != '\r') Line.Append(value);
            }
        }
        public override void Write(string value) { if (value != null) foreach (var c in value) Write(c); }
        public override void WriteLine(string value) { Write(value); Write('\n'); }
    }

    /// <summary>Logs update/draw counts every 5 seconds, so a stalled start shows up in logcat.</summary>
    internal class Heartbeat : Microsoft.Xna.Framework.DrawableGameComponent
    {
        private int Updates, Draws;
        private DateTime Next = DateTime.UtcNow;
        public Heartbeat(Microsoft.Xna.Framework.Game game) : base(game) { DrawOrder = int.MaxValue; }
        public override void Update(Microsoft.Xna.Framework.GameTime gameTime)
        {
            Updates++;
            if (DateTime.UtcNow < Next) return;
            Next = DateTime.UtcNow.AddSeconds(5);
            var screen = GameFacade.Screens?.CurrentUIScreen?.GetType().Name ?? "none";
            global::Android.Util.Log.Info("FreeSO", $"heartbeat: updates={Updates} draws={Draws} screen={screen} " +
                $"viewport={GraphicsDevice?.Viewport.Width}x{GraphicsDevice?.Viewport.Height}");
        }
        public override void Draw(Microsoft.Xna.Framework.GameTime gameTime) { Draws++; }
    }
}
