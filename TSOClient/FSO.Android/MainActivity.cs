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
        AlwaysRetainTaskState = true,
        LaunchMode = LaunchMode.SingleInstance,
        ScreenOrientation = ScreenOrientation.SensorLandscape,
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden |
                               ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode)]
    public class MainActivity : Microsoft.Xna.Framework.AndroidGameActivity
    {
        private static string CrashFile => Path.Combine(Application.Context.FilesDir.AbsolutePath, "crash.txt");
        private static bool Started;
        private TextView Status;

        protected override void OnCreate(Bundle bundle)
        {
            base.OnCreate(bundle);
            Window.AddFlags(WindowManagerFlags.Fullscreen | WindowManagerFlags.KeepScreenOn);

            AppDomain.CurrentDomain.UnhandledException += (s, e) => WriteCrash(e.ExceptionObject?.ToString());
            AndroidEnvironment.UnhandledExceptionRaiser += (s, e) => WriteCrash(e.Exception?.ToString());

            if (Started) return;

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

        private static void WriteCrash(string text)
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
                    RunOnUiThread(() => RunGame(root));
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

            var tsoDir = Path.Combine(root, "TSO", "TSOClient") + "/";
            FSOEnvironment.ContentDir = "Content/";
            FSOEnvironment.GFXContentDir = "Content/iOS/"; // GLES shaders
            FSOEnvironment.UserDir = root;
            FSOEnvironment.Linux = true;
            FSOEnvironment.DirectX = false;
            FSOEnvironment.SoftwareKeyboard = true;
            FSOEnvironment.SoftwareDepth = true;
            FSOEnvironment.UseMRT = false;
            FSOEnvironment.GLVer = 2;
            FSOEnvironment.Enable3D = true;
            FSOEnvironment.EnableNPOTMip = false;
            FSOEnvironment.TexCompress = false;
            FSOEnvironment.TexCompressSupport = false;
            FSOEnvironment.MSAASupport = false;
            FSOEnvironment.GameThread = Thread.CurrentThread;
            FSOEnvironment.MissingTSO = !File.Exists(Path.Combine(tsoDir, "tuning.dat"));
            FSOEnvironment.TextInputPrompt = PromptText;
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
            SetContentView((View)game.Services.GetService(typeof(View)));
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
}
