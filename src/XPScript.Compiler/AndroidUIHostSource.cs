namespace XPScript.Compiler;

internal static class AndroidUIHostSource
{
    public static string Build(bool debug)
        => Code
            .Replace("__XPSCRIPT_ANDROID_DEBUG__", debug ? "true" : "false", StringComparison.Ordinal)
            .Replace("[assembly: UsesPermission(global::Android.Manifest.Permission.Camera)]", string.Empty, StringComparison.Ordinal);

    public const string Code = """
using System.Text.Json;
using System.Collections.Concurrent;
using global::Android.App;
using global::Android.Content.PM;
using global::Android.OS;
using global::Android.Util;
using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.UI;
using AndroidX.Camera.Core;
using AndroidX.Camera.Lifecycle;
using AndroidX.Camera.View;
using AndroidX.Core.Content;
using AndroidX.Lifecycle;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Android;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Platform;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Controls.Primitives;
using Avalonia.Themes.Fluent;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace XPScript.UI.Android;

internal sealed class GeneratedAndroidCarouselControl : UserControl
{
    private readonly StackPanel _root = new() { Spacing = 6 };
    private readonly Border _viewport = new() { ClipToBounds = true };
    private readonly ContentControl _slideContent = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly StackPanel _indicators = new() { Orientation = Avalonia.Layout.Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 8 };
    private readonly Avalonia.Controls.Button _previous = new() { Content = "‹", MinWidth = 44, MinHeight = 44, Padding = new Thickness(4) };
    private readonly Avalonia.Controls.Button _next = new() { Content = "›", MinWidth = 44, MinHeight = 44, Padding = new Thickness(4) };
    private readonly Grid _frame = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
    private DispatcherTimer? _autoAdvanceTimer;
    private Point? _pointerStart;
    private int _currentIndex;

    public event EventHandler<int>? CurrentItemChanged;
    public Func<string, Control>? LoadImage { get; set; }
    public IReadOnlyList<string> Sources
    {
        get => _sources;
        set
        {
            _sources = value?.ToArray() ?? Array.Empty<string>();
            _currentIndex = Math.Clamp(_currentIndex, 0, Math.Max(0, _sources.Count - 1));
            RebuildSlides();
            RestartAutoAdvance();
        }
    }
    private IReadOnlyList<string> _sources = Array.Empty<string>();
    public bool Loop { get; set; }
    public int? AutoAdvanceMilliseconds
    {
        get => _autoAdvanceMilliseconds;
        set
        {
            if (value is < 250) throw new ArgumentOutOfRangeException(nameof(value), "Carousel auto-advance interval must be at least 250 milliseconds.");
            _autoAdvanceMilliseconds = value;
            RestartAutoAdvance();
        }
    }
    private int? _autoAdvanceMilliseconds;
    public int CurrentIndex
    {
        get => _currentIndex;
        set => SetCurrentIndex(value, notify: false);
    }

    public GeneratedAndroidCarouselControl()
    {
        var imagePanel = new Grid { ClipToBounds = true };
        imagePanel.Children.Add(_slideContent);
        _viewport.Child = imagePanel;
        _frame.Children.Add(_previous);
        Grid.SetColumn(_viewport, 1);
        _frame.Children.Add(_viewport);
        Grid.SetColumn(_next, 2);
        _frame.Children.Add(_next);
        AutomationProperties.SetName(_previous, "Previous carousel item");
        AutomationProperties.SetName(_next, "Next carousel item");
        _root.Children.Add(_frame);
        _root.Children.Add(_indicators);
        Content = _root;
        _previous.Click += (_, _) => Navigate(-1);
        _next.Click += (_, _) => Navigate(1);
        _viewport.AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
        _viewport.AddHandler(InputElement.PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Tunnel);
        AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    private void RebuildSlides()
    {
        var slides = new List<Control>(_sources.Count);
        _indicators.Children.Clear();
        for (var index = 0; index < _sources.Count; index++)
        {
            var slide = new Grid { MinHeight = 220, HorizontalAlignment = HorizontalAlignment.Stretch };
            var image = LoadImage?.Invoke(_sources[index]) ?? new TextBlock { Text = "Image could not be loaded." };
            image.HorizontalAlignment = HorizontalAlignment.Stretch;
            slide.Children.Add(image);
            slides.Add(slide);
            var indicator = new Avalonia.Controls.Button { Content = "○", MinWidth = 32, MinHeight = 32, Padding = new Thickness(0) };
            AutomationProperties.SetName(indicator, $"Carousel item {index + 1}");
            var capturedIndex = index;
            indicator.Click += (_, _) => SetCurrentIndex(capturedIndex, notify: true);
            _indicators.Children.Add(indicator);
        }
        _slides = slides;
        UpdatePresentation();
    }

    private IReadOnlyList<Control> _slides = Array.Empty<Control>();

    private void UpdatePresentation()
    {
        _slideContent.Content = _currentIndex >= 0 && _currentIndex < _slides.Count ? _slides[_currentIndex] : null;
        _previous.IsEnabled = Loop || _currentIndex > 0;
        _next.IsEnabled = Loop || _currentIndex + 1 < _sources.Count;
        for (var index = 0; index < _indicators.Children.Count; index++)
            if (_indicators.Children[index] is Avalonia.Controls.Button indicator) indicator.Content = index == _currentIndex ? "●" : "○";
    }

    private void SetCurrentIndex(int index, bool notify)
    {
        if (_sources.Count == 0) index = 0;
        else index = Loop ? (index % _sources.Count + _sources.Count) % _sources.Count : Math.Clamp(index, 0, _sources.Count - 1);
        var changed = index != _currentIndex;
        _currentIndex = index;
        UpdatePresentation();
        if (notify && changed) CurrentItemChanged?.Invoke(this, _currentIndex);
    }

    private void Navigate(int delta)
    {
        if (_sources.Count == 0) return;
        var next = _currentIndex + delta;
        if (!Loop && (next < 0 || next >= _sources.Count)) return;
        SetCurrentIndex(next, notify: true);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs args)
    {
        if (!args.GetCurrentPoint(_viewport).Properties.IsLeftButtonPressed) return;
        _pointerStart = args.GetPosition(_viewport);
        args.Pointer.Capture(_viewport);
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs args)
    {
        if (_pointerStart is not { } start) return;
        var delta = args.GetPosition(_viewport).X - start.X;
        _pointerStart = null;
        args.Pointer.Capture(null);
        if (Math.Abs(delta) >= 48) Navigate(delta < 0 ? 1 : -1);
    }

    private void OnKeyDown(object? sender, KeyEventArgs args)
    {
        if (args.Key == Key.Left) { Navigate(-1); args.Handled = true; }
        else if (args.Key == Key.Right) { Navigate(1); args.Handled = true; }
    }

    private void RestartAutoAdvance()
    {
        _autoAdvanceTimer?.Stop();
        _autoAdvanceTimer = null;
        if (_autoAdvanceMilliseconds is not > 0 || _sources.Count < 2) return;
        _autoAdvanceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(_autoAdvanceMilliseconds.Value) };
        _autoAdvanceTimer.Tick += (_, _) =>
        {
            if (_currentIndex + 1 >= _sources.Count && !Loop) { _autoAdvanceTimer?.Stop(); return; }
            Navigate(1);
        };
        _autoAdvanceTimer.Start();
    }
}

internal static class AndroidDebugMode
{
    public const bool Enabled = __XPSCRIPT_ANDROID_DEBUG__;
}

internal sealed record ChoiceItem(string Text, string Value);

public sealed class App : Avalonia.Application
{
    public override void OnFrameworkInitializationCompleted()
    {
        Styles.Add(new FluentTheme());
        if (ApplicationLifetime is IActivityApplicationLifetime activityLifetime)
            activityLifetime.MainViewFactory = () => new MainView();
        base.OnFrameworkInitializationCompleted();
    }
}

[Activity(
    Label = "XPScript",
    Theme = "@style/Theme.AppCompat.DayNight.NoActionBar",
    MainLauncher = true,
    Exported = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public sealed class MainActivity : AvaloniaMainActivity
{
    internal static event Action<string, string>? FilePicked;
    private static string _pendingFileField = string.Empty;
    private static long _pendingFileMaxBytes = 8L * 1024 * 1024;
    private static bool _pendingFileMultiple;
    private static string _pendingFileAccept = string.Empty;

    internal void OpenFileField(string fieldName, long maxBytes, bool multiple, string accept)
    {
        _pendingFileField = fieldName ?? string.Empty;
        _pendingFileMaxBytes = Math.Clamp(maxBytes, 1, 64L * 1024 * 1024);
        _pendingFileMultiple = multiple;
        _pendingFileAccept = accept ?? string.Empty;
        var intent = new global::Android.Content.Intent(global::Android.Content.Intent.ActionOpenDocument)
            .AddCategory(global::Android.Content.Intent.CategoryOpenable)
            .SetType(GetAndroidMimeFilter(accept));
        intent.PutExtra(global::Android.Content.Intent.ExtraAllowMultiple, multiple);
        StartActivityForResult(intent, 7102);
    }

    private static string GetAndroidMimeFilter(string accept)
    {
        var values = (accept ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var mime = values.FirstOrDefault(value => value.Contains('/') && !value.EndsWith("/*", StringComparison.Ordinal));
        if (!string.IsNullOrWhiteSpace(mime)) return mime;
        var wildcard = values.FirstOrDefault(value => value.EndsWith("/*", StringComparison.Ordinal));
        return string.IsNullOrWhiteSpace(wildcard) ? "*/*" : wildcard;
    }

    protected override void OnActivityResult(int requestCode, global::Android.App.Result resultCode, global::Android.Content.Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != 7102 || resultCode != Result.Ok || data is null || _pendingFileField.Length == 0) return;
        try
        {
            var uris = new List<global::Android.Net.Uri>();
            if (data.Data is not null) uris.Add(data.Data);
            if (data.ClipData is not null)
                for (var index = 0; index < data.ClipData.ItemCount; index++)
                    if (data.ClipData.GetItemAt(index)?.Uri is { } uri && !uris.Any(existing => existing.Equals(uri))) uris.Add(uri);
            if (!_pendingFileMultiple && uris.Count > 1) uris = uris.Take(1).ToList();
            var files = new List<object>();
            foreach (var uri in uris)
            {
                var resolver = ContentResolver ?? throw new InvalidOperationException("Android content resolver is unavailable.");
                var fileName = QueryDisplayName(resolver, uri);
                var contentType = resolver.GetType(uri) ?? "application/octet-stream";
                if (!AcceptsAndroidFile(fileName, contentType))
                    throw new IOException($"{fileName} does not match the configured UIFile Accept types.");
                using var input = resolver.OpenInputStream(uri) ?? throw new IOException("Android could not read the selected file.");
                using var output = new MemoryStream();
                var buffer = new byte[81920];
                while (output.Length <= _pendingFileMaxBytes)
                {
                    var remaining = _pendingFileMaxBytes + 1 - output.Length;
                    var read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                    if (read <= 0) break;
                    output.Write(buffer, 0, read);
                    if (output.Length > _pendingFileMaxBytes)
                        throw new IOException($"{fileName} exceeds the {_pendingFileMaxBytes} byte UIFile limit.");
                }
                files.Add(new { fileName, contentType, base64 = Convert.ToBase64String(output.ToArray()) });
            }
            FilePicked?.Invoke(_pendingFileField, JsonSerializer.Serialize(files));
        }
        catch (Exception exception)
        {
            Log.Error("XPScript", "Android UIFile selection failed: " + exception.Message);
        }
        finally
        {
            _pendingFileField = string.Empty;
            _pendingFileMultiple = false;
            _pendingFileAccept = string.Empty;
        }
    }

    private static string QueryDisplayName(global::Android.Content.ContentResolver resolver, global::Android.Net.Uri uri)
    {
        const string displayNameColumn = "_display_name";
        using var cursor = resolver.Query(uri, new[] { displayNameColumn }, null, null, null);
        if (cursor is not null && cursor.MoveToFirst())
        {
            var index = cursor.GetColumnIndex(displayNameColumn);
            var name = index >= 0 ? cursor.GetString(index) : null;
            if (!string.IsNullOrWhiteSpace(name)) return global::System.IO.Path.GetFileName(name);
        }
        return "upload";
    }

    private static bool AcceptsAndroidFile(string fileName, string contentType)
    {
        if (string.IsNullOrWhiteSpace(_pendingFileAccept)) return true;
        return _pendingFileAccept.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(value => value.Length > 0 && value[0] == '.' && fileName.EndsWith(value, StringComparison.OrdinalIgnoreCase) ||
                          value.EndsWith("/*", StringComparison.Ordinal) && contentType.StartsWith(value[..^1], StringComparison.OrdinalIgnoreCase) ||
                          value.Equals(contentType, StringComparison.OrdinalIgnoreCase));
    }

    internal void RequestCameraPermission()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(23) && ContextCompat.CheckSelfPermission(this, global::Android.Manifest.Permission.Camera) != global::Android.Content.PM.Permission.Granted)
            RequestPermissions(new[] { global::Android.Manifest.Permission.Camera }, 7001);
    }
    protected override void OnDestroy() { if (ReferenceEquals(Current, this)) Current = null; base.OnDestroy(); }
    internal static MainActivity? Current { get; private set; }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        Current = this;
        if (Intent?.GetBooleanExtra("xpscript.appdebug", false) == true)
            System.Environment.SetEnvironmentVariable("XPSCRIPT_APPDEBUG", "1");
        base.OnCreate(savedInstanceState);
    }

    protected override void OnStart()
    {
        base.OnStart();
        Log.Info("XPScript", "XPSCRIPT-LIFECYCLE=start");
    }

    protected override void OnResume()
    {
        base.OnResume();
        Log.Info("XPScript", "XPSCRIPT-LIFECYCLE=resume");
    }

    protected override void OnPause()
    {
        Log.Info("XPScript", "XPSCRIPT-LIFECYCLE=pause");
        base.OnPause();
    }

    protected override void OnStop()
    {
        Log.Info("XPScript", "XPSCRIPT-LIFECYCLE=stop");
        base.OnStop();
    }
}

[Application]
public class AndroidApp : AvaloniaAndroidApplication<App>
{
    protected AndroidApp(nint javaReference, global::Android.Runtime.JniHandleOwnership transfer)
        : base(javaReference, transfer)
    {
    }
}

public sealed class MainView : UserControl
{
    internal static MainView? Current { get; private set; }
    private static int _runtimeStarted;
    private readonly ContentControl _contentHost = new();
    private readonly Stack<Control?> _screenStack = new();
    private readonly Grid _root = new();
    private readonly Dictionary<string, StackPanel> _toastRegions = new(StringComparer.OrdinalIgnoreCase);
    private int _toastSequence;

    public MainView()
    {
        Current = this;
        _contentHost.Content = HomeContent();
        _root.Children.Add(_contentHost);
        AddToastRegion("top-left", HorizontalAlignment.Left, VerticalAlignment.Top);
        AddToastRegion("top-right", HorizontalAlignment.Right, VerticalAlignment.Top);
        AddToastRegion("bottom-left", HorizontalAlignment.Left, VerticalAlignment.Bottom);
        AddToastRegion("bottom-right", HorizontalAlignment.Right, VerticalAlignment.Bottom);
        Content = _root;

        if (Interlocked.Exchange(ref _runtimeStarted, 1) == 0)
        {
            if (AndroidDebugMode.Enabled)
                System.Environment.SetEnvironmentVariable("XPSCRIPT_RUNTIME_DEBUG", "1");
            Console.AndroidLog = (text, isError) => Log.WriteLine(
                isError ? LogPriority.Error : LogPriority.Info, "XPScript", text);
            _ = Task.Run(RunXPScript);
        }
    }

    private static void RunXPScript()
    {
        try
        {
            System.Environment.ExitCode = 0;
            Program.Main(Array.Empty<string>());
            if (System.Environment.ExitCode == 0)
                Log.Info("XPScript", "XPSCRIPT-EXIT=0");
            else
                Log.Error("XPScript", "XPSCRIPT-EXIT=" + System.Environment.ExitCode);
        }
        catch (Exception exception)
        {
            Log.Error("XPScript", exception.ToString());
            if (AndroidDebugMode.Enabled)
                Log.Error("XPScript", "XPSCRIPT-DEBUG-DUMP=" + exception);
            Log.Error("XPScript", "XPSCRIPT-EXIT=1");
        }
    }

    internal void ShowForm(Control form)
    {
        _screenStack.Push(_contentHost.Content as Control);
        _contentHost.Content = form;
    }

    internal void RestoreHome()
    {
        if (_screenStack.Count > 0)
        {
            _contentHost.Content = _screenStack.Pop();
            return;
        }
        _contentHost.Content = HomeContent();
    }

    internal void ShowToast(Control toast, string position, int durationSeconds)
    {
        if (!_toastRegions.TryGetValue(position, out var region)) region = _toastRegions["top-right"];
        // New items stay at the selected edge: top regions prepend, while
        // bottom anchored regions append so older items move upward.
        toast.ZIndex = Interlocked.Increment(ref _toastSequence);
        region.Spacing = -10;
        if (position.StartsWith("bottom", StringComparison.OrdinalIgnoreCase)) region.Children.Add(toast);
        else region.Children.Insert(0, toast);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Clamp(durationSeconds, 1, 30)) };
        timer.Tick += (_, _) => { timer.Stop(); CloseToast(toast); };
        timer.Start();
    }

    internal static void CloseToast(Control toast)
    {
        if (toast.Parent is Panel panel) panel.Children.Remove(toast);
    }

    private void AddToastRegion(string name, HorizontalAlignment horizontal, VerticalAlignment vertical)
    {
        var region = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(16),
            HorizontalAlignment = horizontal,
            VerticalAlignment = vertical,
            MaxWidth = 420,
            IsHitTestVisible = true
        };
        _toastRegions[name] = region;
        _root.Children.Add(region);
    }

    private static Control HomeContent() => new Grid();
}


internal sealed class GeneratedAndroidMedia3Player : IDisposable
{
    private readonly IExoPlayer _player;
    private readonly Media3Listener _listener;
    private bool _disposed;

    public event EventHandler<bool>? IsPlayingChanged;
    public event EventHandler<int>? PlaybackStateChanged;
    public event EventHandler<string>? PlaybackError;

    public GeneratedAndroidMedia3Player(global::Android.Content.Context context)
    {
        _player = new ExoPlayerBuilder(context).Build()
            ?? throw new InvalidOperationException("Media3 ExoPlayerBuilder returned no player.");
        _listener = new Media3Listener(this);
        _player.AddListener(_listener);
    }

    public void Attach(PlayerView view)
    {
        ThrowIfDisposed();
        view.Player = _player;
    }

    public void SetSource(string source)
    {
        ThrowIfDisposed();
        if (!System.Uri.TryCreate(source, System.UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https" or "file" or "content" or "android.resource"))
            throw new InvalidOperationException("UIForm Video source must be an absolute supported media URI.");
        _player.SetMediaItem(MediaItem.FromUri(global::Android.Net.Uri.Parse(uri.AbsoluteUri)));
        _player.Prepare();
    }

    public void Play() { ThrowIfDisposed(); _player.Play(); }
    public void Pause() { ThrowIfDisposed(); _player.Pause(); }
    public void Stop() { ThrowIfDisposed(); _player.Stop(); }
    public bool IsPlaying => !_disposed && _player.IsPlaying;
    public long Position => _disposed ? 0 : Math.Max(0, _player.CurrentPosition);
    public long Duration => _disposed ? 0 : Math.Max(0, _player.Duration);
    public float Volume
    {
        get => _disposed ? 0 : _player.Volume;
        set
        {
            ThrowIfDisposed();
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0 || value > 1)
                throw new ArgumentOutOfRangeException(nameof(value), "Media volume must be between 0 and 1.");
            _player.Volume = value;
        }
    }
    public void SeekTo(long position) { ThrowIfDisposed(); if (position < 0) throw new ArgumentOutOfRangeException(nameof(position)); _player.SeekTo(position); }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _player.RemoveListener(_listener);
        _player.Release();
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private sealed class Media3Listener : Java.Lang.Object, IPlayerListener
    {
        private readonly GeneratedAndroidMedia3Player _owner;

        public Media3Listener(GeneratedAndroidMedia3Player owner) => _owner = owner;

        public void OnIsPlayingChanged(bool isPlaying) => _owner.IsPlayingChanged?.Invoke(_owner, isPlaying);
        public void OnPlaybackStateChanged(int playbackState) => _owner.PlaybackStateChanged?.Invoke(_owner, playbackState);
        public void OnPlayerError(PlaybackException? error) => _owner.PlaybackError?.Invoke(_owner, error?.Message ?? "Media3 playback error.");
    }
}

internal sealed class GeneratedAndroidCameraPreviewControl : NativeControlHost
{
    private PreviewView? _previewView;
    private ProcessCameraProvider? _cameraProvider;
    private ImageCapture? _imageCapture;

    public Task<string> CapturePhotoAsync(string outputPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        if (_imageCapture is null) throw new InvalidOperationException("Camera preview is not initialized.");
        var root = Path.GetFullPath(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData));
        var fullPath = Path.GetFullPath(Path.IsPathRooted(outputPath) ? outputPath : Path.Combine(root, outputPath));
        if (outputPath.Contains("..", StringComparison.Ordinal) || !fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Camera photo output path must remain inside the application sandbox.", nameof(outputPath));
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var options = new ImageCapture.OutputFileOptions.Builder(new Java.IO.File(fullPath)).Build();
        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var context = global::Android.App.Application.Context ?? throw new InvalidOperationException("Android application context is unavailable.");
        _imageCapture.TakePicture(options, ContextCompat.GetMainExecutor(context)!, new PhotoCaptureCallback(completion, fullPath));
        return completion.Task;
    }

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        var context = global::Android.App.Application.Context ?? throw new InvalidOperationException("Android application context is unavailable.");
        if (ContextCompat.CheckSelfPermission(context, global::Android.Manifest.Permission.Camera) != global::Android.Content.PM.Permission.Granted)
            throw new InvalidOperationException("Camera permission has not been granted.");
        if (MainActivity.Current is not ILifecycleOwner lifecycleOwner)
            throw new InvalidOperationException("Android camera preview requires a lifecycle owner.");
        _previewView = new PreviewView(context);
        var future = ProcessCameraProvider.GetInstance(context);
        future.AddListener(new Java.Lang.Runnable(() =>
        {
            _cameraProvider = future.Get() as ProcessCameraProvider ?? throw new InvalidOperationException("CameraX provider is unavailable.");
            var preview = new Preview.Builder().Build();
            _imageCapture = new ImageCapture.Builder().Build();
            preview.SetSurfaceProvider(ContextCompat.GetMainExecutor(context)!, _previewView.SurfaceProvider);
            _cameraProvider.UnbindAll();
            _cameraProvider.BindToLifecycle(lifecycleOwner, CameraSelector.DefaultBackCamera, preview, _imageCapture);
        }), ContextCompat.GetMainExecutor(context));
        return new PlatformHandle(_previewView.Handle, "Android.CameraX.PreviewView");
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        _cameraProvider?.UnbindAll();
        _cameraProvider?.Dispose();
        _cameraProvider = null;
        _imageCapture?.Dispose();
        _imageCapture = null;
        _previewView?.Dispose();
        _previewView = null;
        base.DestroyNativeControlCore(control);
    }

    private sealed class PhotoCaptureCallback : Java.Lang.Object, ImageCapture.IOnImageSavedCallback
    {
        private readonly TaskCompletionSource<string> _completion;
        private readonly string _outputPath;
        public PhotoCaptureCallback(TaskCompletionSource<string> completion, string outputPath) { _completion = completion; _outputPath = outputPath; }
        public void OnError(ImageCaptureException exception) => _completion.TrySetException(new InvalidOperationException(exception.Message ?? "Camera photo capture failed."));
        public void OnImageSaved(ImageCapture.OutputFileResults output) => _completion.TrySetResult(_outputPath);
    }
}

internal sealed class GeneratedAndroidVideoControl : NativeControlHost
{
    private GeneratedAndroidMedia3Player? _mediaPlayer;
    private PlayerView? _playerView;
    private string _source = string.Empty;

    public string Source
    {
        get => _source;
        set
        {
            _source = value ?? string.Empty;
            if (_mediaPlayer is not null && _source.Length > 0)
                _mediaPlayer.SetSource(_source);
        }
    }
    public bool IsPlaying => _mediaPlayer?.IsPlaying == true;
    public long Position => _mediaPlayer?.Position ?? 0;
    public long Duration => _mediaPlayer?.Duration ?? 0;
    public event EventHandler<bool>? IsPlayingChanged
    {
        add { if (_mediaPlayer is not null) _mediaPlayer.IsPlayingChanged += value; }
        remove { if (_mediaPlayer is not null) _mediaPlayer.IsPlayingChanged -= value; }
    }
    public event EventHandler<int>? PlaybackStateChanged
    {
        add { if (_mediaPlayer is not null) _mediaPlayer.PlaybackStateChanged += value; }
        remove { if (_mediaPlayer is not null) _mediaPlayer.PlaybackStateChanged -= value; }
    }
    public event EventHandler<string>? PlaybackError
    {
        add { if (_mediaPlayer is not null) _mediaPlayer.PlaybackError += value; }
        remove { if (_mediaPlayer is not null) _mediaPlayer.PlaybackError -= value; }
    }
    public void Play() => (_mediaPlayer ?? throw new InvalidOperationException("Video player is not initialized.")).Play();
    public void Pause() => (_mediaPlayer ?? throw new InvalidOperationException("Video player is not initialized.")).Pause();
    public void Stop() => (_mediaPlayer ?? throw new InvalidOperationException("Video player is not initialized.")).Stop();
    public void SeekTo(long position) => (_mediaPlayer ?? throw new InvalidOperationException("Video player is not initialized.")).SeekTo(position);

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        var context = global::Android.App.Application.Context
            ?? throw new InvalidOperationException("Android application context is unavailable.");
        _mediaPlayer = new GeneratedAndroidMedia3Player(context);
        _playerView = new PlayerView(context);
        _mediaPlayer.Attach(_playerView);
        if (_source.Length > 0) _mediaPlayer.SetSource(_source);
        return new PlatformHandle(_playerView.Handle, "Android.Media3.PlayerView");
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        _mediaPlayer?.Dispose();
        _mediaPlayer = null;
        _playerView?.Dispose();
        _playerView = null;
        base.DestroyNativeControlCore(control);
    }
}

internal sealed class GeneratedAndroidAudioControl : Control, IDisposable
{
    private readonly GeneratedAndroidMedia3Player _mediaPlayer;
    private string _source = string.Empty;
    private bool _disposed;

    public GeneratedAndroidAudioControl()
    {
        var context = global::Android.App.Application.Context
            ?? throw new InvalidOperationException("Android application context is unavailable.");
        _mediaPlayer = new GeneratedAndroidMedia3Player(context);
        IsVisible = false;
        Width = 0;
        Height = 0;
    }

    public string Source
    {
        get => _source;
        set
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _source = value ?? string.Empty;
            if (_source.Length > 0) _mediaPlayer.SetSource(_source);
        }
    }
    public bool IsPlaying => _mediaPlayer.IsPlaying;
    public long Position => _mediaPlayer.Position;
    public long Duration => _mediaPlayer.Duration;
    public event EventHandler<bool> IsPlayingChanged { add => _mediaPlayer.IsPlayingChanged += value; remove => _mediaPlayer.IsPlayingChanged -= value; }
    public event EventHandler<int> PlaybackStateChanged { add => _mediaPlayer.PlaybackStateChanged += value; remove => _mediaPlayer.PlaybackStateChanged -= value; }
    public event EventHandler<string> PlaybackError { add => _mediaPlayer.PlaybackError += value; remove => _mediaPlayer.PlaybackError -= value; }
    public float Volume { get => _mediaPlayer.Volume; set => _mediaPlayer.Volume = value; }
    public void Play() => _mediaPlayer.Play();
    public void Pause() => _mediaPlayer.Pause();
    public void Stop() => _mediaPlayer.Stop();
    public void SeekTo(long position) => _mediaPlayer.SeekTo(position);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _mediaPlayer.Dispose();
        GC.SuppressFinalize(this);
    }
}

public static class AndroidFormHost
{
    private static readonly ConcurrentDictionary<string, Avalonia.Controls.NativeWebView> WebViews = new(StringComparer.Ordinal);

    public static void ShowToast(string requestJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestJson);
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => ShowToast(requestJson));
            return;
        }
        using var document = JsonDocument.Parse(requestJson);
        var root = document.RootElement;
        var message = root.TryGetProperty("message", out var messageValue) ? messageValue.GetString() ?? string.Empty : string.Empty;
        var title = root.TryGetProperty("title", out var titleValue) ? titleValue.GetString() ?? string.Empty : string.Empty;
        var kind = root.TryGetProperty("kind", out var kindValue) ? kindValue.GetString() ?? "normal" : "normal";
        var position = NormalizeToastPosition(root.TryGetProperty("position", out var positionValue) ? positionValue.GetString() : null);
        var duration = root.TryGetProperty("durationSeconds", out var durationValue) && durationValue.TryGetInt32(out var seconds) ? seconds : 5;
        var background = root.TryGetProperty("background", out var backgroundValue) ? backgroundValue.GetString() ?? string.Empty : string.Empty;
        if (MainView.Current is null) throw new InvalidOperationException("XPScript Android UIForm host is not initialized.");
        var warning = kind.Equals("warning", StringComparison.OrdinalIgnoreCase);
        var close = new Avalonia.Controls.Button
        {
            Content = "×", Width = 36, Height = 36, Padding = new Thickness(0),
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), FontSize = 24,
            VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right
        };
        AutomationProperties.SetName(close, "Close notification");
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(title) ? warning ? "Warning" : "Message" : title,
            FontWeight = FontWeight.Bold, Foreground = warning ? Brushes.Red : Brushes.Black,
            VerticalAlignment = VerticalAlignment.Center
        });
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        var body = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = warning ? Brushes.Red : Brushes.Black };
        var toast = new Border
        {
            Background = ParseToastBrush(background), BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(12),
            BoxShadow = new BoxShadows(new BoxShadow { Blur = 14, Color = Color.FromArgb(80, 0, 0, 0), OffsetY = 3 }),
            Child = new StackPanel { Spacing = 6, Children = { header, body } }
        };
        close.Click += (_, _) => MainView.CloseToast(toast);
        MainView.Current.ShowToast(toast, position, duration);
    }

    private static string NormalizeToastPosition(string? value)
        => (value ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "top-left" or "topleft" => "top-left",
            "bottom-left" or "bottomleft" => "bottom-left",
            "bottom-right" or "bottomright" => "bottom-right",
            _ => "top-right"
        };

    private static IBrush? ParseToastBrush(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return Brush.Parse(value); }
        catch (FormatException) { return null; }
    }

    public static string ShowDialog(string requestJson) => ShowDialog(requestJson, null);

    public static string ShowDialog(string requestJson, Func<string, string, string>? eventCallback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestJson);
        if (MainView.Current is null)
            throw new InvalidOperationException("XPScript Android UIForm host is not initialized.");

        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        void Show()
        {
            using var document = JsonDocument.Parse(requestJson);
            var request = document.RootElement;
            var instanceId = request.TryGetProperty("instanceId", out var instanceIdValue) ? instanceIdValue.GetString() ?? string.Empty : string.Empty;
            var focusFirstError = !request.TryGetProperty("focusFirstError", out var focusFirstErrorValue) || focusFirstErrorValue.ValueKind != JsonValueKind.False;
            var fields = request.TryGetProperty("fields", out var fieldArray) && fieldArray.ValueKind == JsonValueKind.Array
                ? fieldArray.EnumerateArray()
                    .Where(x => !x.GetProperty("type").GetString()!.Equals("HiddenField", StringComparison.OrdinalIgnoreCase))
                    .ToArray()
                : Array.Empty<JsonElement>();
            var hiddenValues = request.TryGetProperty("fields", out var allFieldArray) && allFieldArray.ValueKind == JsonValueKind.Array
                ? allFieldArray.EnumerateArray()
                    .Where(x => x.GetProperty("type").GetString()!.Equals("HiddenField", StringComparison.OrdinalIgnoreCase))
                    .Where(x => x.TryGetProperty("value", out _))
                    .ToDictionary(x => x.GetProperty("name").GetString() ?? string.Empty,
                        x => x.GetProperty("value").Clone(),
                        StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);

            var editors = new Dictionary<string, Control>(StringComparer.OrdinalIgnoreCase);
            var fieldsWithoutChangeHandlers = fields
                .Where(field =>
                    (field.TryGetProperty("hasChangeHandler", out var handler) && handler.ValueKind == JsonValueKind.False ||
                     !field.TryGetProperty("hasChangeHandler", out _)) &&
                    (!field.TryGetProperty("changeCallback", out var callback) || callback.ValueKind != JsonValueKind.True) &&
                    (!field.TryGetProperty("onChange", out var changeHandler) || changeHandler.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(changeHandler.GetString())))
                .Select(field => field.GetProperty("name").GetString() ?? string.Empty)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var mediaControls = new Dictionary<string, Control>(StringComparer.OrdinalIgnoreCase);
            var progressControls = new Dictionary<string, Avalonia.Controls.ProgressBar>(StringComparer.OrdinalIgnoreCase);
            var validationErrors = new Dictionary<string, TextBlock>(StringComparer.OrdinalIgnoreCase);
            var fieldContainers = new Dictionary<string, Control>(StringComparer.OrdinalIgnoreCase);
            var fieldLabels = new Dictionary<string, TextBlock>(StringComparer.OrdinalIgnoreCase);
            var actionButtons = new Dictionary<string, Avalonia.Controls.Button>(StringComparer.OrdinalIgnoreCase);
            var namedGrids = new Dictionary<string, Grid>(StringComparer.OrdinalIgnoreCase);
            var componentGrids = new Dictionary<string, Grid>(StringComparer.OrdinalIgnoreCase);
            var gridDefinitions = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
            var gridParentIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var gridColumnCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var fieldParentIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var fieldOwnEnabled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var fieldOwnVisible = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var buttonParentIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var buttonOwnEnabled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var buttonOwnVisible = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var panel = new StackPanel { Spacing = 12, Margin = new Thickness(16), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Stretch };
            if (request.TryGetProperty("background", out var formBackground) && formBackground.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(formBackground.GetString()))
            {
                try { panel.Background = Brush.Parse(formBackground.GetString()!); }
                catch (FormatException) { }
            }
            TabControl? tabControl = null;
            var dispatchingFieldChange = false;

            void DispatchMediaEvent(string fieldName, string eventKind, string submittedValue = "")
            {
                if (eventCallback is null) return;
                try
                {
                    var actionState = eventCallback(eventKind + ":" + fieldName, submittedValue);
                ApplyActionState(actionState, editors, mediaControls, progressControls, validationErrors, fieldContainers, fieldLabels, actionButtons, componentGrids, gridDefinitions, gridParentIds, fieldParentIds, fieldOwnEnabled, fieldOwnVisible, buttonParentIds, buttonOwnEnabled, buttonOwnVisible, tabControl);
                }
                catch (Exception exception)
                {
                    Log.Error("XPScript", "UIForm media event '" + eventKind + "' callback failed: " + exception);
                }
            }

            void AttachMediaEvents(string fieldName, Control control)
            {
                switch (control)
                {
                    case GeneratedAndroidVideoControl video:
                        video.IsPlayingChanged += (_, playing) => DispatchMediaEvent(fieldName, playing ? "play" : "pause", JsonSerializer.Serialize(new { position = video.Position, duration = video.Duration, isPlaying = playing }));
                        video.PlaybackStateChanged += (_, state) => { if (state == 4) DispatchMediaEvent(fieldName, "ended", JsonSerializer.Serialize(new { position = video.Position, duration = video.Duration, isPlaying = false })); };
                        video.PlaybackError += (_, error) => DispatchMediaEvent(fieldName, "error", JsonSerializer.Serialize(new { message = error, position = video.Position, duration = video.Duration, isPlaying = false }));
                        break;
                    case GeneratedAndroidAudioControl audio:
                        audio.IsPlayingChanged += (_, playing) => DispatchMediaEvent(fieldName, playing ? "play" : "pause", JsonSerializer.Serialize(new { position = audio.Position, duration = audio.Duration, isPlaying = playing }));
                        audio.PlaybackStateChanged += (_, state) => { if (state == 4) DispatchMediaEvent(fieldName, "ended", JsonSerializer.Serialize(new { position = audio.Position, duration = audio.Duration, isPlaying = false })); };
                        audio.PlaybackError += (_, error) => DispatchMediaEvent(fieldName, "error", JsonSerializer.Serialize(new { message = error, position = audio.Position, duration = audio.Duration, isPlaying = false }));
                        break;
                }
            }

            void DispatchFieldChange(string fieldName, string value, bool autocompleteText = false)
            {
                if (eventCallback is null || dispatchingFieldChange || fieldsWithoutChangeHandlers.Contains(fieldName)) return;
                try
                {
                    dispatchingFieldChange = true;
                    var field = fields.FirstOrDefault(candidate =>
                        candidate.TryGetProperty("name", out var name) &&
                        string.Equals(name.GetString(), fieldName, StringComparison.OrdinalIgnoreCase));
                    var hasSearchHandler = autocompleteText &&
                        field.TryGetProperty("onSearchHandler", out var searchHandler) &&
                        searchHandler.ValueKind == JsonValueKind.String &&
                        !string.IsNullOrWhiteSpace(searchHandler.GetString());
                    var actionState = eventCallback((hasSearchHandler ? "search:" : "change:") + fieldName, value);
                    ApplyActionState(actionState, editors, mediaControls, progressControls, validationErrors, fieldContainers, fieldLabels, actionButtons, componentGrids, gridDefinitions, gridParentIds, fieldParentIds, fieldOwnEnabled, fieldOwnVisible, buttonParentIds, buttonOwnEnabled, buttonOwnVisible, tabControl);
                    if (hasSearchHandler && field.TryGetProperty("onChange", out var changeHandler) && changeHandler.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(changeHandler.GetString()))
                    {
                        var changeState = eventCallback("change:" + fieldName, value);
                        ApplyActionState(changeState, editors, mediaControls, progressControls, validationErrors, fieldContainers, fieldLabels, actionButtons, componentGrids, gridDefinitions, gridParentIds, fieldParentIds, fieldOwnEnabled, fieldOwnVisible, buttonParentIds, buttonOwnEnabled, buttonOwnVisible, tabControl);
                    }
                }
                catch (Exception exception)
                {
                    Log.Error("XPScript", "UIForm field change callback failed: " + exception);
                }
                finally
                {
                    dispatchingFieldChange = false;
                }
            }

            void DispatchFileSelection(string fieldName, string fileJson)
            {
                if (eventCallback is null || dispatchingFieldChange) return;
                try
                {
                    dispatchingFieldChange = true;
                    var state = eventCallback("file:" + fieldName, fileJson);
                    ApplyActionState(state, editors, mediaControls, progressControls, validationErrors, fieldContainers, fieldLabels, actionButtons, componentGrids, gridDefinitions, gridParentIds, fieldParentIds, fieldOwnEnabled, fieldOwnVisible, buttonParentIds, buttonOwnEnabled, buttonOwnVisible, tabControl);
                }
                catch (Exception exception)
                {
                    Log.Error("XPScript", "Android UIFile callback failed: " + exception.Message);
                }
                finally
                {
                    dispatchingFieldChange = false;
                }
            }

            string SerializeEditorChangeValue(Control editor)
            {
                var value = GetEditorValue(editor);
                return value is Array ? JsonSerializer.Serialize(value) : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
            }

            void DispatchComponentEvent(string fieldName, string eventKind, Control editor, Avalonia.Input.KeyEventArgs? key = null)
            {
                if (eventCallback is null || dispatchingFieldChange) return;
                try
                {
                    dispatchingFieldChange = true;
                    var componentValue = key is null ? GetEditorValue(editor) : null;
                    var value = key is null
                        ? componentValue is Array ? JsonSerializer.Serialize(componentValue) : Convert.ToString(componentValue, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty
                        : JsonSerializer.Serialize(new { key = string.IsNullOrEmpty(key.KeySymbol) ? key.Key.ToString() : key.KeySymbol, code = key.PhysicalKey switch { >= Avalonia.Input.PhysicalKey.A and <= Avalonia.Input.PhysicalKey.Z => "Key" + key.PhysicalKey, >= Avalonia.Input.PhysicalKey.Digit0 and <= Avalonia.Input.PhysicalKey.Digit9 => key.PhysicalKey.ToString(), _ => key.PhysicalKey.ToString() }, altKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Alt), ctrlKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Control), shiftKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift), metaKey = key.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Meta) });
                    var actionState = eventCallback(eventKind + ":" + fieldName, value);
                    ApplyActionState(actionState, editors, mediaControls, progressControls, validationErrors, fieldContainers, fieldLabels, actionButtons, componentGrids, gridDefinitions, gridParentIds, fieldParentIds, fieldOwnEnabled, fieldOwnVisible, buttonParentIds, buttonOwnEnabled, buttonOwnVisible, tabControl);
                }
                catch (Exception exception)
                {
                    Log.Error("XPScript", "UIForm component event '" + eventKind + "' callback failed: " + exception);
                }
                finally
                {
                    dispatchingFieldChange = false;
                }
            }

            void DisposeMediaControls()
            {
                foreach (var control in mediaControls.Values)
                    if (control is IDisposable disposable)
                        disposable.Dispose();
                RemoveWebViews(instanceId);
            }

            var bootText = request.TryGetProperty("bootText", out var bootTextValue) ? bootTextValue.GetString() ?? string.Empty : string.Empty;
            var bootImage = request.TryGetProperty("bootImage", out var bootImageValue) ? bootImageValue.GetString() ?? string.Empty : string.Empty;
            if (bootImage.Length > 0)
            {
                try
                {
                    var image = new Avalonia.Controls.Image { MaxHeight = 240, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center };
                    var container = new Border { Child = image, HorizontalAlignment = HorizontalAlignment.Center };
                    panel.Children.Add(container);
                    _ = LoadAndroidImageAsync(container, image, bootImage, "Strict", string.Empty);
                }
                catch (Exception exception)
                {
                    Log.Error("XPScript", "UIForm boot image failed: " + exception.Message);
                }
            }
            if (bootText.Length > 0)
                panel.Children.Add(new TextBlock { Text = bootText, FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center });

            if (request.TryGetProperty("title", out var title))
            {
                var formTitle = title.GetString() ?? "XPScript";
                panel.Children.Add(new TextBlock { Text = formTitle, FontSize = 24 });
                if (MainActivity.Current is not null)
                    MainActivity.Current.Title = formTitle;
            }

            var tabPanels = new Dictionary<string, StackPanel>(StringComparer.OrdinalIgnoreCase);
            if (request.TryGetProperty("tabs", out var tabs) && tabs.ValueKind == JsonValueKind.Array && tabs.GetArrayLength() > 0)
            {
                var tabItems = new List<TabItem>();
                foreach (var tab in tabs.EnumerateArray())
                {
                    var tabName = tab.GetProperty("name").GetString() ?? string.Empty;
                    var tabLabel = tab.TryGetProperty("label", out var tabLabelValue) ? tabLabelValue.GetString() ?? tabName : tabName;
                    var tabPanel = new StackPanel { Spacing = 12 };
                    tabPanels[tabName] = tabPanel;
                    tabItems.Add(new TabItem
                    {
                        Header = new Border
                        {
                            Padding = new Thickness(18, 10),
                            Margin = new Thickness(2, 0),
                            Background = tab.TryGetProperty("background", out var backgroundValue) && !string.IsNullOrWhiteSpace(backgroundValue.GetString()) ? Avalonia.Media.Brush.Parse(backgroundValue.GetString()!) : null,
                            Child = new TextBlock
                            {
                                Text = tabLabel,
                                FontSize = tab.TryGetProperty("fontSize", out var fontSizeValue) && fontSizeValue.ValueKind == JsonValueKind.Number ? fontSizeValue.GetDouble() : 16,
                                FontFamily = tab.TryGetProperty("font", out var fontValue) && !string.IsNullOrWhiteSpace(fontValue.GetString()) ? new Avalonia.Media.FontFamily(fontValue.GetString()!) : null,
                                FontWeight = tab.TryGetProperty("bold", out var boldValue) && boldValue.ValueKind == JsonValueKind.True ? FontWeight.Bold : FontWeight.SemiBold
                            }
                        },
                        Tag = tabName,
                        Content = new ScrollViewer { Content = tabPanel }
                    });
                }
                tabControl = new TabControl
                {
                    ItemsSource = tabItems,
                    TabStripPlacement = string.Equals(request.TryGetProperty("tabPlacement", out var tabPlacementValue) ? tabPlacementValue.GetString() : null, "Bottom", StringComparison.OrdinalIgnoreCase) ? Dock.Bottom : Dock.Top,
                    Margin = new Thickness(0, 8, 0, 8),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch
                };
                void ApplyTabStyles()
                {
                    var activeName = tabControl.SelectedItem is TabItem selectedItem ? selectedItem.Tag?.ToString() ?? string.Empty : string.Empty;
                    for (var index = 0; index < tabItems.Count; index++)
                    {
                        var tab = tabs[index];
                        var selected = string.Equals(tab.GetProperty("name").GetString(), activeName, StringComparison.OrdinalIgnoreCase);
                        var header = (Border)tabItems[index].Header!;
                        var text = (TextBlock)header.Child!;
                        var background = selected && tab.TryGetProperty("selectedBackground", out var sb) ? sb.GetString() : tab.TryGetProperty("background", out var bg) ? bg.GetString() : null;
                        var color = selected && tab.TryGetProperty("selectedFontColor", out var sc) ? sc.GetString() : tab.TryGetProperty("fontColor", out var fc) ? fc.GetString() : null;
                        var font = selected && tab.TryGetProperty("selectedFont", out var sf) ? sf.GetString() : tab.TryGetProperty("font", out var f) ? f.GetString() : null;
                        var size = selected && tab.TryGetProperty("selectedFontSize", out var ss) && ss.ValueKind == JsonValueKind.Number ? ss.GetDouble() : tab.TryGetProperty("fontSize", out var fs) && fs.ValueKind == JsonValueKind.Number ? fs.GetDouble() : 16;
                        var bold = selected && tab.TryGetProperty("selectedBold", out var sbold) && sbold.ValueKind == JsonValueKind.True || !selected && tab.TryGetProperty("bold", out var boldValue) && boldValue.ValueKind == JsonValueKind.True;
                        header.Background = string.IsNullOrWhiteSpace(background) ? null : Avalonia.Media.Brush.Parse(background!);
                        text.Foreground = string.IsNullOrWhiteSpace(color) ? Avalonia.Media.Brushes.Black : Avalonia.Media.Brush.Parse(color!);
                        text.FontFamily = string.IsNullOrWhiteSpace(font) ? null : new Avalonia.Media.FontFamily(font!);
                        text.FontSize = size;
                        text.FontWeight = bold ? FontWeight.Bold : FontWeight.SemiBold;
                    }
                }
                tabControl.SelectionChanged += (_, _) => ApplyTabStyles();
                var activeTab = request.TryGetProperty("activeTab", out var activeTabValue) ? activeTabValue.GetString() ?? string.Empty : string.Empty;
                var selected = tabItems.FindIndex(item => string.Equals(item.Tag?.ToString(), activeTab, StringComparison.OrdinalIgnoreCase));
                tabControl.SelectedIndex = selected >= 0 ? selected : 0;
                ApplyTabStyles();
                panel.Children.Add(tabControl);
            }

            var componentPanels = new Dictionary<string, StackPanel>(StringComparer.OrdinalIgnoreCase);
            var fileFieldButtons = new Dictionary<string, Avalonia.Controls.Button>(StringComparer.OrdinalIgnoreCase);
            if (request.TryGetProperty("grids", out var grids) && grids.ValueKind == JsonValueKind.Array)
            {
                foreach (var gridDefinition in grids.EnumerateArray())
                {
                    var gridName = gridDefinition.GetProperty("name").GetString() ?? string.Empty;
                    var columns = gridDefinition.TryGetProperty("columns", out var columnValue) && columnValue.TryGetInt32(out var count) ? Math.Max(1, count) : 1;
                    var grid = new Grid();
                    if (gridDefinition.TryGetProperty("width", out var gridWidthValue) && gridWidthValue.ValueKind == JsonValueKind.Number && gridWidthValue.TryGetDouble(out var gridWidth)) grid.Width = gridWidth;
                    if (gridDefinition.TryGetProperty("height", out var gridHeightValue) && gridHeightValue.ValueKind == JsonValueKind.Number && gridHeightValue.TryGetDouble(out var gridHeight)) grid.Height = gridHeight;
                    var gridEnabledState = !gridDefinition.TryGetProperty("enabled", out var gridEnabled) || gridEnabled.ValueKind != JsonValueKind.False;
                    var gridVisibleState = !gridDefinition.TryGetProperty("visible", out var gridVisible) || gridVisible.ValueKind != JsonValueKind.False;
                    grid.IsEnabled = gridEnabledState;
                    grid.IsVisible = gridVisibleState;
                    for (var column = 0; column < columns; column++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                    var gridColumns = Math.Max(1, columns);
                    var gridId = gridDefinition.TryGetProperty("id", out var gridIdValue) ? gridIdValue.GetString() ?? gridName : gridName;
                    if (gridName.Length > 0) namedGrids[gridName] = grid;
                    if (gridId.Length > 0) { componentGrids[gridId] = grid; gridDefinitions[gridId] = gridDefinition; }
                    if (gridId.Length > 0) gridColumnCounts[gridId] = gridColumns;
                    var gridRows = gridDefinition.TryGetProperty("layoutRow", out var layoutRowValue) && layoutRowValue.TryGetInt32(out var layoutRow) ? Math.Max(0, layoutRow - 1) : 0;
                    var gridColumn = gridDefinition.TryGetProperty("layoutColumn", out var layoutColumnValue) && layoutColumnValue.TryGetInt32(out var layoutColumn) ? Math.Clamp(layoutColumn - 1, 0, gridColumns - 1) : 0;
                    var gridColumnSpan = gridDefinition.TryGetProperty("columnSpan", out var gridColumnSpanValue) && gridColumnSpanValue.TryGetInt32(out var configuredColumnSpan) ? Math.Clamp(configuredColumnSpan, 1, gridColumns - gridColumn) : gridColumns;
                    var gridRowSpan = gridDefinition.TryGetProperty("rowSpan", out var gridRowSpanValue) && gridRowSpanValue.TryGetInt32(out var configuredRowSpan) ? Math.Max(1, configuredRowSpan) : 1;
                    while (grid.RowDefinitions.Count < gridRows + gridRowSpan) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                    Grid.SetRow(grid, gridRows);
                    Grid.SetColumn(grid, gridColumn);
                    Grid.SetColumnSpan(grid, gridColumnSpan);
                    Grid.SetRowSpan(grid, gridRowSpan);
                    var gridTabName = gridDefinition.TryGetProperty("tabName", out var gridTabValue) ? gridTabValue.GetString() ?? string.Empty : string.Empty;
                    var gridParentId = gridDefinition.TryGetProperty("parentId", out var gridParentValue) ? gridParentValue.GetString() ?? string.Empty : string.Empty;
                    if (gridId.Length > 0) gridParentIds[gridId] = gridParentId;
                }

                foreach (var gridDefinition in grids.EnumerateArray())
                {
                    var gridName = gridDefinition.GetProperty("name").GetString() ?? string.Empty;
                    var gridId = gridDefinition.TryGetProperty("id", out var gridIdValue) ? gridIdValue.GetString() ?? gridName : gridName;
                    var grid = gridId.Length > 0 && componentGrids.TryGetValue(gridId, out var registeredGrid) ? registeredGrid : null;
                    if (grid is null) continue;
                    if (gridDefinition.TryGetProperty("width", out var patchWidthValue) && patchWidthValue.ValueKind == JsonValueKind.Number && patchWidthValue.TryGetDouble(out var patchWidth)) grid.Width = patchWidth;
                    if (gridDefinition.TryGetProperty("height", out var patchHeightValue) && patchHeightValue.ValueKind == JsonValueKind.Number && patchHeightValue.TryGetDouble(out var patchHeight)) grid.Height = patchHeight;
                    var gridTabName = gridDefinition.TryGetProperty("tabName", out var gridTabValue) ? gridTabValue.GetString() ?? string.Empty : string.Empty;
                    var gridParentId = gridDefinition.TryGetProperty("parentId", out var gridParentValue) ? gridParentValue.GetString() ?? string.Empty : string.Empty;
                    if (gridParentId.Length > 0 && componentPanels.TryGetValue(gridParentId, out var parentComponentPanel))
                        parentComponentPanel.Children.Add(grid);
                    else if (gridParentId.Length > 0 && componentGrids.TryGetValue(gridParentId, out var parentComponentGrid))
                    {
                        var parentColumns = gridColumnCounts.GetValueOrDefault(gridParentId, 1);
                        var row = gridDefinition.TryGetProperty("layoutRow", out var nestedRowValue) && nestedRowValue.TryGetInt32(out var configuredNestedRow) ? Math.Max(0, configuredNestedRow - 1) : parentComponentGrid.RowDefinitions.Count;
                        var column = gridDefinition.TryGetProperty("layoutColumn", out var nestedColumnValue) && nestedColumnValue.TryGetInt32(out var configuredNestedColumn) ? Math.Clamp(configuredNestedColumn - 1, 0, parentColumns - 1) : 0;
                        var columnSpan = gridDefinition.TryGetProperty("columnSpan", out var nestedColumnSpanValue) && nestedColumnSpanValue.TryGetInt32(out var configuredNestedColumnSpan) ? Math.Clamp(configuredNestedColumnSpan, 1, parentColumns - column) : parentColumns;
                        var rowSpan = gridDefinition.TryGetProperty("rowSpan", out var nestedRowSpanValue) && nestedRowSpanValue.TryGetInt32(out var configuredNestedRowSpan) ? Math.Max(1, configuredNestedRowSpan) : 1;
                        while (parentComponentGrid.RowDefinitions.Count < row + rowSpan) parentComponentGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                        Grid.SetRow(grid, row);
                        Grid.SetColumn(grid, column);
                        Grid.SetColumnSpan(grid, columnSpan);
                        Grid.SetRowSpan(grid, rowSpan);
                        parentComponentGrid.Children.Add(grid);
                    }
                    else if (gridTabName.Length > 0 && tabPanels.TryGetValue(gridTabName, out var gridTabPanel)) gridTabPanel.Children.Add(grid);
                    else panel.Children.Add(grid);
                }
            }

            foreach (var field in fields)
            {
                var name = field.GetProperty("name").GetString() ?? string.Empty;
                var componentId = field.TryGetProperty("id", out var componentIdValue) ? componentIdValue.GetString() ?? string.Empty : string.Empty;
                var label = field.TryGetProperty("label", out var labelValue) ? labelValue.GetString() ?? name : name;
                var type = field.GetProperty("type").GetString() ?? "TextField";

                var tabName = field.TryGetProperty("tabName", out var tabNameValue) ? tabNameValue.GetString() ?? string.Empty : string.Empty;
                var gridName = field.TryGetProperty("gridName", out var gridNameValue) ? gridNameValue.GetString() ?? string.Empty : string.Empty;
                var targetPanel = tabName.Length > 0 && tabPanels.TryGetValue(tabName, out var fieldTabPanel) ? fieldTabPanel : panel;
                var targetGrid = gridName.Length > 0 && namedGrids.TryGetValue(gridName, out var fieldGrid) ? fieldGrid : null;
                var parentId = field.TryGetProperty("parentId", out var parentIdValue) ? parentIdValue.GetString() ?? string.Empty : string.Empty;
                fieldParentIds[name] = parentId;
                fieldOwnEnabled[name] = !field.TryGetProperty("enabled", out var ownEnabledValue) || ownEnabledValue.ValueKind != JsonValueKind.False;
                fieldOwnVisible[name] = !field.TryGetProperty("visible", out var ownVisibleValue) || ownVisibleValue.ValueKind != JsonValueKind.False;
                if (parentId.Length > 0 && componentGrids.TryGetValue(parentId, out var parentGrid))
                    targetGrid = parentGrid;
                var ancestorEnabled = true;
                var ancestorVisible = true;
                for (var ancestorId = parentId; ancestorId.Length > 0 && componentGrids.TryGetValue(ancestorId, out var ancestorGrid);)
                {
                    ancestorEnabled &= ancestorGrid.IsEnabled;
                    ancestorVisible &= ancestorGrid.IsVisible;
                    if (!gridParentIds.TryGetValue(ancestorId, out var parentGridId)) break;
                    ancestorId = parentGridId;
                }
                if (parentId.Length > 0 && componentPanels.TryGetValue(parentId, out var parentPanel))
                {
                    targetPanel = parentPanel;
                    targetGrid = null;
                }
                var fieldContainer = new StackPanel { Spacing = 4, Margin = new Thickness(4) };
                fieldContainer.IsVisible = (!field.TryGetProperty("visible", out var fieldVisible) || fieldVisible.ValueKind != JsonValueKind.False) && ancestorVisible;
                fieldContainers[name] = fieldContainer;
                if (label.Length > 0 && type is not ("Separator" or "Spacer" or "Image"))
                {
                    var labelBlock = new TextBlock { Text = label };
                    fieldLabels[name] = labelBlock;
                    fieldContainer.Children.Add(labelBlock);
                }
                if (field.TryGetProperty("tooltip", out var tooltipValue) && tooltipValue.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(tooltipValue.GetString()))
                    ToolTip.SetTip(fieldContainer, tooltipValue.GetString());

                var fieldCornerRadius = field.TryGetProperty("cornerRadius", out var fieldCornerRadiusValue) && fieldCornerRadiusValue.TryGetDouble(out var fieldRadius) ? fieldRadius : 0;
                var placeholder = field.TryGetProperty("placeholder", out var placeholderValue) && placeholderValue.ValueKind == JsonValueKind.String
                    ? placeholderValue.GetString() ?? string.Empty
                    : string.Empty;
                var listViewRows = field.TryGetProperty("listViewRows", out var listViewRowsValue) && listViewRowsValue.ValueKind == JsonValueKind.Array
                    ? listViewRowsValue.EnumerateArray().Select(row => row.Clone()).ToArray()
                    : Array.Empty<JsonElement>();
                var listViewColumns = field.TryGetProperty("listViewColumns", out var listViewColumnsValue) && listViewColumnsValue.ValueKind == JsonValueKind.Array
                    ? listViewColumnsValue.EnumerateArray().Select(column => column.GetString() ?? string.Empty).ToArray()
                    : Array.Empty<string>();
                Control editor = type switch
                {
                    "CheckBox" => new Avalonia.Controls.CheckBox(),
                    "Switch" => new Avalonia.Controls.ToggleSwitch(),
                    "Video" => CreateVideo(field),
                    "Audio" => CreateAudio(field),
                    "ProgressBar" => CreateProgressBar(field),
                    "ActivityIndicator" => CreateActivityIndicator(field),
                    "WebView" => CreateWebView(field, instanceId, name),
                    "CameraPreview" => CreateCameraPreview(),
                    "Map" => CreateUnsupportedComponent("Map is not available in the Android UIForm host."),
                    "DocumentViewer" => CreateUnsupportedComponent("Document viewing is not available in the Android UIForm host."),
                    "FileField" => new Avalonia.Controls.Button { Content = label.Length == 0 ? "Choose file" : label, HorizontalAlignment = HorizontalAlignment.Left },
                    "Carousel" => CreateCarousel(field),
                    "DateField" => new Avalonia.Controls.CalendarDatePicker(),
                    "TimeField" => new Avalonia.Controls.TimePicker
                    {
                        UseSeconds = HasTemporalSecondPrecision(field, "timeMinimum", "timeMaximum")
                    },
                    "DateTimeField" => new AndroidDateTimeFieldEditor(
                        HasTemporalSecondPrecision(field, "dateTimeMinimum", "dateTimeMaximum")),
                    "MonthField" => new AndroidMonthFieldEditor(),
                    "WeekField" => new AndroidWeekFieldEditor(),
                    "ColorField" => new AndroidColorFieldEditor(),
                    "TextField" => new TextBox { PlaceholderText = placeholder, CornerRadius = new CornerRadius(fieldCornerRadius) },
                    "TextArea" => new TextBox { PlaceholderText = placeholder, AcceptsReturn = true, MinHeight = 120, CornerRadius = new CornerRadius(fieldCornerRadius) },
                    "RichTextField" => new TextBox { AcceptsReturn = true, MinHeight = 120, CornerRadius = new CornerRadius(fieldCornerRadius) },
                    "PasswordField" => new TextBox { PlaceholderText = placeholder, PasswordChar = '•', CornerRadius = new CornerRadius(fieldCornerRadius) },
                    "NumberField" or "DecimalField" or "CurrencyField" => CreateNumberField(field),
                    "EmailField" => CreateSpecialTextField(placeholder, fieldCornerRadius, Avalonia.Input.TextInput.TextInputContentType.Email),
                    "UrlField" => CreateSpecialTextField(placeholder, fieldCornerRadius, Avalonia.Input.TextInput.TextInputContentType.Url),
                    "TelField" => CreateSpecialTextField(placeholder, fieldCornerRadius, Avalonia.Input.TextInput.TextInputContentType.Digits),
                    "ListBox" => CreateChoiceEditor(field, multiple: false, radio: false),
                    "ListView" => CreateListViewControl(listViewRows, listViewColumns,
                        field.TryGetProperty("multiSelect", out var multiSelect) && multiSelect.ValueKind == JsonValueKind.True,
                        field.TryGetProperty("selectedIndexes", out var selectedListIndexes) && selectedListIndexes.ValueKind == JsonValueKind.Array
                            ? selectedListIndexes.EnumerateArray().Where(index => index.TryGetInt32(out _)).Select(index => index.GetInt32()).ToArray()
                            : Array.Empty<int>()),
                    "MultiListBox" or "MultiSelect" => CreateChoiceEditor(field, multiple: true, radio: false),
                    "CheckBoxGroup" => CreateChoiceEditor(field, multiple: true, radio: false, checkBoxes: true),
                    "LookupField" or "AutoCompleteField" => CreateChoiceComboBox(field, editable: true),
                    "RadioGroup" => CreateChoiceEditor(field, multiple: false, radio: true),
                    "Select" => CreateChoiceComboBox(field, editable: false),
                    "RangeField" => CreateRangeField(field),
                    "Separator" => new Separator(),
                    "Spacer" => new Border { Height = 16 },
                    "Image" => CreateImage(field),
                    "Icon" => CreateIcon(field),
                    "Card" or "Panel" => CreateCard(field),
                    "ScrollView" => CreateScrollView(field),
                    _ => new TextBox { CornerRadius = new CornerRadius(fieldCornerRadius) }
                };

                AutomationProperties.SetAutomationId(editor, "xps-field-" + (componentId.Length > 0 ? componentId : name));
                if (!string.IsNullOrWhiteSpace(label)) AutomationProperties.SetName(editor, label);
                var accessibilityHidden = field.TryGetProperty("accessibilityHidden", out var accessibilityHiddenValue) && accessibilityHiddenValue.ValueKind == JsonValueKind.True;
                var displayOnly = field.TryGetProperty("isDisplayOnly", out var displayOnlyValue) && displayOnlyValue.ValueKind == JsonValueKind.True;
                editor.Focusable = !accessibilityHidden && (!field.TryGetProperty("focusable", out var focusableValue) || focusableValue.ValueKind != JsonValueKind.False);
                editor.IsTabStop = !accessibilityHidden && (!field.TryGetProperty("isTabStop", out var tabStopValue) || tabStopValue.ValueKind != JsonValueKind.False);
                if (displayOnly) { editor.Focusable = false; editor.IsTabStop = false; }
                if (displayOnly && !accessibilityHidden && !field.TryGetProperty("accessibleName", out _))
                    AutomationProperties.SetName(editor, string.Empty);
                if (field.TryGetProperty("tabIndex", out var tabIndexValue) && tabIndexValue.TryGetInt32(out var tabIndex)) editor.TabIndex = tabIndex;
                if (field.TryGetProperty("accessibleName", out var accessibleNameValue) && accessibleNameValue.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(accessibleNameValue.GetString()))
                    AutomationProperties.SetName(editor, accessibleNameValue.GetString()!);
                var accessibleHelp = string.Join(" ", new[]
                {
                    field.TryGetProperty("accessibleDescription", out var accessibleDescriptionValue) ? accessibleDescriptionValue.GetString() : string.Empty,
                    field.TryGetProperty("accessibleHelpText", out var accessibleHelpTextValue) ? accessibleHelpTextValue.GetString() : string.Empty
                }.Where(value => !string.IsNullOrWhiteSpace(value)));
                if (accessibleHelp.Length > 0) AutomationProperties.SetHelpText(editor, accessibleHelp);
                AutomationProperties.SetIsRequiredForForm(editor, field.TryGetProperty("required", out var requiredValue) && requiredValue.ValueKind == JsonValueKind.True);
                if (accessibilityHidden) AutomationProperties.SetAccessibilityView(editor, AccessibilityView.Raw);
                if (field.TryGetProperty("accessibleLive", out var accessibleLiveValue) && accessibleLiveValue.ValueKind == JsonValueKind.String)
                    AutomationProperties.SetLiveSetting(editor, ParseLiveSetting(accessibleLiveValue.GetString()));
                if (field.TryGetProperty("accessKey", out var accessKeyValue) && accessKeyValue.ValueKind == JsonValueKind.String)
                    AutomationProperties.SetAccessKey(editor, accessKeyValue.GetString() ?? string.Empty);
                if (field.TryGetProperty("hotKey", out var hotKeyValue) && hotKeyValue.ValueKind == JsonValueKind.String)
                    AutomationProperties.SetAcceleratorKey(editor, hotKeyValue.GetString() ?? string.Empty);
                if (field.TryGetProperty("width", out var widthValue) && widthValue.ValueKind == JsonValueKind.Number && widthValue.TryGetDouble(out var width)) editor.Width = width;
                if (field.TryGetProperty("height", out var heightValue) && heightValue.ValueKind == JsonValueKind.Number && heightValue.TryGetDouble(out var height)) editor.Height = height;
                if (editor is TemplatedControl styledEditor)
                {
                    if (field.TryGetProperty("fontSize", out var fontSizeValue) && fontSizeValue.ValueKind == JsonValueKind.Number && fontSizeValue.TryGetDouble(out var fontSize)) styledEditor.FontSize = fontSize;
                    if (field.TryGetProperty("font", out var fontValue) && fontValue.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(fontValue.GetString())) styledEditor.FontFamily = new FontFamily(fontValue.GetString()!);
                }
                // Keep the automation id as the resource id; exposing the id as the name makes Android report it as field text.
                if (field.TryGetProperty("value", out var value) && value.ValueKind != JsonValueKind.Null)
                    SetEditorValue(editor, value);
                SetTemporalBounds(editor, field);
                ClampTemporalEditorToBounds(editor);

                editor.IsEnabled = (!field.TryGetProperty("enabled", out var enabled) || enabled.ValueKind != JsonValueKind.False) && ancestorEnabled;
                ApplyEditorReadOnly(editor, field.TryGetProperty("readOnly", out var readOnly) && readOnly.ValueKind == JsonValueKind.True);
                fieldContainer.Children.Add(editor);
                if (type == "ListView")
                {
                    var emptyState = new TextBlock
                    {
                        Text = "No items.",
                        Tag = "xps-listview-empty",
                        IsVisible = listViewRows.Length == 0,
                        Margin = new Thickness(8),
                        HorizontalAlignment = HorizontalAlignment.Center
                    };
                    AutomationProperties.SetName(emptyState, "No items");
                    fieldContainer.Children.Add(emptyState);
                }
                if (componentId.Length > 0)
                {
                    if (editor is Border { Child: StackPanel cardPanel }) componentPanels[componentId] = cardPanel;
                    else if (editor is ScrollViewer { Content: StackPanel scrollPanel }) componentPanels[componentId] = scrollPanel;
                }

                if (editor is Avalonia.Controls.ProgressBar progressControl) progressControls[name] = progressControl;
                if (editor is Avalonia.Controls.ProgressBar && !string.IsNullOrWhiteSpace(label))
                    AutomationProperties.SetName(editor, label);
                if (type == "Carousel" && editor is GeneratedAndroidCarouselControl carouselControl &&
                    field.TryGetProperty("onChange", out var carouselChangeHandler) && carouselChangeHandler.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(carouselChangeHandler.GetString()))
                {
                    carouselControl.CurrentItemChanged += (_, selectedIndex) =>
                    {
                        if (selectedIndex < 0) return;
                        DispatchFieldChange(name, selectedIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    };
                }
                if (type == "FileField" && editor is Avalonia.Controls.Button fileButton)
                {
                    fileFieldButtons[name] = fileButton;
                    var maxFileBytes = field.TryGetProperty("maxFileBytes", out var maxFileBytesElement) && maxFileBytesElement.TryGetInt64(out var configuredMaxBytes) ? configuredMaxBytes : 8L * 1024 * 1024;
                    var multiple = field.TryGetProperty("multiple", out var multipleElement) && multipleElement.ValueKind == JsonValueKind.True;
                    var accept = field.TryGetProperty("accept", out var acceptElement) ? acceptElement.GetString() ?? string.Empty : string.Empty;
                    fileButton.Click += (_, _) => MainActivity.Current?.OpenFileField(name, maxFileBytes, multiple, accept);
                }
                if (type is "Separator" or "Spacer" or "Image" or "Icon" or "Card" or "Panel" or "ScrollView" or "WebView" or "CameraPreview" or "FileField" or "Carousel" or "ProgressBar" or "ActivityIndicator")
                {
                    void WireComponentEvent(string property, string eventKind, Action attach)
                    {
                        if (field.TryGetProperty(property, out var handler) && handler.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(handler.GetString())) attach();
                    }
                    WireComponentEvent("onClick", "click", () => editor.AddHandler(InputElement.TappedEvent, (_, _) => DispatchComponentEvent(name, "click", editor)));
                    WireComponentEvent("onDoubleClick", "doubleclick", () => editor.AddHandler(InputElement.DoubleTappedEvent, (_, _) => DispatchComponentEvent(name, "doubleclick", editor)));
                    WireComponentEvent("onRightClick", "rightclick", () =>
                    {
                        InputElement.SetIsHoldingEnabled(editor, true);
                        editor.AddHandler(InputElement.HoldingEvent, (_, e) => { if (e.HoldingState == HoldingState.Completed) DispatchComponentEvent(name, "rightclick", editor); });
                    });
                    WireComponentEvent("onFocus", "focus", () => editor.GotFocus += (_, _) => DispatchComponentEvent(name, "focus", editor));
                    WireComponentEvent("onBlur", "blur", () => editor.LostFocus += (_, _) => DispatchComponentEvent(name, "blur", editor));
                    WireComponentEvent("onKeyDown", "keydown", () => editor.AddHandler(InputElement.KeyDownEvent, (_, e) => DispatchComponentEvent(name, "keydown", editor, e)));
                    WireComponentEvent("onKeyUp", "keyup", () => editor.AddHandler(InputElement.KeyUpEvent, (_, e) => DispatchComponentEvent(name, "keyup", editor, e)));
                    AddFieldContainer(field, fieldContainer, targetPanel, targetGrid);
                    continue;
                }

                editors[name] = editor;
                if (type != "ListView")
                {
                    void WireEditorEvent(string property, Action attach)
                    {
                        if (field.TryGetProperty(property, out var handler) && handler.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(handler.GetString())) attach();
                    }
                    WireEditorEvent("onClick", () => editor.AddHandler(InputElement.TappedEvent, (_, _) => DispatchComponentEvent(name, "click", editor)));
                    WireEditorEvent("onDoubleClick", () => editor.AddHandler(InputElement.DoubleTappedEvent, (_, _) => DispatchComponentEvent(name, "doubleclick", editor)));
                    WireEditorEvent("onRightClick", () =>
                    {
                        InputElement.SetIsHoldingEnabled(editor, true);
                        editor.AddHandler(InputElement.HoldingEvent, (_, args) => { if (args.HoldingState == HoldingState.Completed) DispatchComponentEvent(name, "rightclick", editor); });
                    });
                    WireEditorEvent("onFocus", () => editor.GotFocus += (_, _) => DispatchComponentEvent(name, "focus", editor));
                    WireEditorEvent("onBlur", () => editor.LostFocus += (_, _) => DispatchComponentEvent(name, "blur", editor));
                    WireEditorEvent("onKeyDown", () => editor.AddHandler(InputElement.KeyDownEvent, (_, args) => DispatchComponentEvent(name, "keydown", editor, args)));
                    WireEditorEvent("onKeyUp", () => editor.AddHandler(InputElement.KeyUpEvent, (_, args) => DispatchComponentEvent(name, "keyup", editor, args)));
                }
                if (type is "Video" or "Audio")
                {
                    mediaControls[name] = editor;
                    AttachMediaEvents(name, editor);
                }
                if (editor is Slider slider)
                    slider.ValueChanged += (_, args) => DispatchFieldChange(name, args.NewValue.ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (editor is Avalonia.Controls.CheckBox checkBox)
                    checkBox.IsCheckedChanged += (_, _) => DispatchFieldChange(name, checkBox.IsChecked == true ? "true" : "false");
                if (editor is Avalonia.Controls.ToggleSwitch toggleSwitch)
                    toggleSwitch.IsCheckedChanged += (_, _) => DispatchFieldChange(name, toggleSwitch.IsChecked == true ? "true" : "false");
                if (editor is Avalonia.Controls.CalendarDatePicker datePicker)
                    datePicker.SelectedDateChanged += (_, _) => DispatchFieldChange(name, GetTemporalEditorValue(datePicker) ?? string.Empty);
                if (editor is Avalonia.Controls.TimePicker timePicker)
                    timePicker.SelectedTimeChanged += (_, _) =>
                    {
                        if (ClampTemporalEditorToBounds(timePicker))
                        {
                            DispatchFieldChange(name, GetTemporalEditorValue(timePicker) ?? string.Empty);
                            return;
                        }
                        DispatchFieldChange(name, GetTemporalEditorValue(timePicker) ?? string.Empty);
                    };
                if (editor is AndroidDateTimeFieldEditor dateTimeEditor)
                {
                    dateTimeEditor.DateEditor.SelectedDateChanged += (_, _) =>
                    {
                        if (ClampTemporalEditorToBounds(dateTimeEditor))
                        {
                            DispatchFieldChange(name, GetTemporalEditorValue(dateTimeEditor) ?? string.Empty);
                            return;
                        }
                        DispatchFieldChange(name, GetTemporalEditorValue(dateTimeEditor) ?? string.Empty);
                    };
                    dateTimeEditor.TimeEditor.SelectedTimeChanged += (_, _) =>
                    {
                        if (ClampTemporalEditorToBounds(dateTimeEditor))
                        {
                            DispatchFieldChange(name, GetTemporalEditorValue(dateTimeEditor) ?? string.Empty);
                            return;
                        }
                        DispatchFieldChange(name, GetTemporalEditorValue(dateTimeEditor) ?? string.Empty);
                    };
                }
                if (editor is AndroidMonthFieldEditor monthEditor)
                {
                    monthEditor.YearEditor.ValueChanged += (_, _) =>
                    {
                        if (ClampTemporalEditorToBounds(monthEditor))
                        {
                            DispatchFieldChange(name, GetTemporalEditorValue(monthEditor) ?? string.Empty);
                            return;
                        }
                        DispatchFieldChange(name, GetTemporalEditorValue(monthEditor) ?? string.Empty);
                    };
                    monthEditor.MonthEditor.SelectionChanged += (_, _) =>
                    {
                        if (ClampTemporalEditorToBounds(monthEditor))
                        {
                            DispatchFieldChange(name, GetTemporalEditorValue(monthEditor) ?? string.Empty);
                            return;
                        }
                        DispatchFieldChange(name, GetTemporalEditorValue(monthEditor) ?? string.Empty);
                    };
                }
                if (editor is AndroidWeekFieldEditor weekEditor)
                {
                    weekEditor.YearEditor.ValueChanged += (_, _) => DispatchFieldChange(name, GetTemporalEditorValue(weekEditor) ?? string.Empty);
                    weekEditor.WeekEditor.ValueChanged += (_, _) => DispatchFieldChange(name, GetTemporalEditorValue(weekEditor) ?? string.Empty);
                }
                if (editor is NumericUpDown numericEditor)
                    numericEditor.ValueChanged += (_, _) => DispatchFieldChange(name, numericEditor.Value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty);
                if (editor is AndroidColorFieldEditor colorField)
                    colorField.ValueEditor.TextChanged += (_, _) => DispatchFieldChange(name, colorField.ValueEditor.Text ?? string.Empty);
                if (editor is TextBox textEditor)
                    textEditor.TextChanged += (_, _) => DispatchFieldChange(name, textEditor.Text ?? string.Empty);
                if (editor is ComboBox comboBox)
                {
                    comboBox.SelectionChanged += (_, _) => DispatchFieldChange(name, Convert.ToString(GetEditorValue(comboBox), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty);
                    if (type is "LookupField" or "AutoCompleteField")
                        comboBox.PropertyChanged += (_, args) => { if (args.Property == ComboBox.TextProperty) DispatchFieldChange(name, comboBox.Text ?? string.Empty, autocompleteText: true); };
                }
                if (editor is ListBox listBox)
                {
                    if (type == "ListView")
                    {
                        int PointerRowIndex(PointerEventArgs args)
                        {
                            var position = args.GetPosition(listBox);
                            foreach (var item in listBox.GetVisualDescendants().OfType<ListBoxItem>())
                                if (item.Bounds.Contains(position)) return listBox.IndexFromContainer(item);
                            return -1;
                        }
                        int TappedRowIndex(TappedEventArgs args)
                        {
                            var position = args.GetPosition(listBox);
                            foreach (var item in listBox.GetVisualDescendants().OfType<ListBoxItem>())
                                if (item.Bounds.Contains(position)) return listBox.IndexFromContainer(item);
                            return -1;
                        }
                        void DispatchListViewEvent(string eventName, int clickedIndex = -1)
                        {
                            if (eventCallback is null) return;
                            var indexes = listBox.SelectionMode.HasFlag(SelectionMode.Multiple)
                                ? listBox.SelectedItems?.Cast<object>().Select(item => Convert.ToInt32(item, System.Globalization.CultureInfo.InvariantCulture)).ToArray() ?? Array.Empty<int>()
                                : listBox.SelectedItem is null ? Array.Empty<int>() : [Convert.ToInt32(listBox.SelectedItem, System.Globalization.CultureInfo.InvariantCulture)];
                            var actionState = eventCallback(eventName + ":" + name, JsonSerializer.Serialize(new { clickedIndex, selectedIndexes = indexes }));
                            ApplyActionState(actionState, editors, mediaControls, progressControls, validationErrors, fieldContainers, fieldLabels, actionButtons, componentGrids, gridDefinitions, gridParentIds, fieldParentIds, fieldOwnEnabled, fieldOwnVisible, buttonParentIds, buttonOwnEnabled, buttonOwnVisible, tabControl);
                        }
                        listBox.SelectionChanged += (_, _) => DispatchListViewEvent("selection");
                        if (field.TryGetProperty("onClick", out var listClick) && listClick.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(listClick.GetString()))
                            listBox.AddHandler(InputElement.TappedEvent, (_, args) => DispatchListViewEvent("click", TappedRowIndex(args)));
                        if (field.TryGetProperty("onDoubleClick", out var listDoubleClick) && listDoubleClick.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(listDoubleClick.GetString()))
                            listBox.AddHandler(InputElement.DoubleTappedEvent, (_, args) => DispatchListViewEvent("doubleclick", TappedRowIndex(args)));
                        if (field.TryGetProperty("onRightClick", out var listRightClick) && listRightClick.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(listRightClick.GetString()))
                        {
                            InputElement.SetIsHoldingEnabled(listBox, true);
                            listBox.AddHandler(InputElement.HoldingEvent, (_, args) =>
                            {
                                if (args.HoldingState != HoldingState.Completed) return;
                                var position = args.Position;
                                var clickedIndex = -1;
                                foreach (var item in listBox.GetVisualDescendants().OfType<ListBoxItem>())
                                    if (item.Bounds.Contains(position)) { clickedIndex = listBox.IndexFromContainer(item); break; }
                                DispatchListViewEvent("rightclick", clickedIndex);
                            });
                        }
                        if (field.TryGetProperty("onFocus", out var listFocus) && listFocus.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(listFocus.GetString()))
                            listBox.GotFocus += (_, _) => DispatchComponentEvent(name, "focus", listBox);
                        if (field.TryGetProperty("onBlur", out var listBlur) && listBlur.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(listBlur.GetString()))
                            listBox.LostFocus += (_, _) => DispatchComponentEvent(name, "blur", listBox);
                        if (field.TryGetProperty("onKeyDown", out var listKeyDown) && listKeyDown.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(listKeyDown.GetString()))
                            listBox.AddHandler(InputElement.KeyDownEvent, (_, args) => DispatchComponentEvent(name, "keydown", listBox, args));
                        if (field.TryGetProperty("onKeyUp", out var listKeyUp) && listKeyUp.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(listKeyUp.GetString()))
                            listBox.AddHandler(InputElement.KeyUpEvent, (_, args) => DispatchComponentEvent(name, "keyup", listBox, args));
                    }
                    else
                        listBox.SelectionChanged += (_, _) => DispatchFieldChange(name, SerializeEditorChangeValue(listBox));
                }
                if (editor is StackPanel radioPanel)
                {
                    if (type is "CheckBoxGroup" or "MultiSelect") editors[name] = radioPanel;
                    foreach (var optionControl in radioPanel.Children.OfType<Control>())
                    {
                        if (optionControl is Avalonia.Controls.RadioButton radio)
                            radio.Click += (_, _) => DispatchFieldChange(name, radio.Tag?.ToString() ?? string.Empty);
                        else if (optionControl is Avalonia.Controls.CheckBox optionCheckBox)
                            optionCheckBox.IsCheckedChanged += (_, _) => DispatchFieldChange(name, SerializeEditorChangeValue(radioPanel));
                        void WireRadioEvent(string property, string eventKind, Action attach)
                        {
                            if (field.TryGetProperty(property, out var handler) && handler.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(handler.GetString())) attach();
                        }
                        WireRadioEvent("onClick", "click", () => optionControl.AddHandler(InputElement.TappedEvent, (_, _) => DispatchComponentEvent(name, "click", radioPanel)));
                        WireRadioEvent("onDoubleClick", "doubleclick", () => optionControl.AddHandler(InputElement.DoubleTappedEvent, (_, _) => DispatchComponentEvent(name, "doubleclick", radioPanel)));
                        WireRadioEvent("onRightClick", "rightclick", () =>
                        {
                            InputElement.SetIsHoldingEnabled(optionControl, true);
                            optionControl.AddHandler(InputElement.HoldingEvent, (_, args) => { if (args.HoldingState == HoldingState.Completed) DispatchComponentEvent(name, "rightclick", radioPanel); });
                        });
                        WireRadioEvent("onFocus", "focus", () => optionControl.GotFocus += (_, _) => DispatchComponentEvent(name, "focus", radioPanel));
                        WireRadioEvent("onBlur", "blur", () => optionControl.LostFocus += (_, _) => DispatchComponentEvent(name, "blur", radioPanel));
                        WireRadioEvent("onKeyDown", "keydown", () => optionControl.AddHandler(InputElement.KeyDownEvent, (_, args) => DispatchComponentEvent(name, "keydown", radioPanel, args)));
                        WireRadioEvent("onKeyUp", "keyup", () => optionControl.AddHandler(InputElement.KeyUpEvent, (_, args) => DispatchComponentEvent(name, "keyup", radioPanel, args)));
                    }
                }
                if (type == "FileField")
                    editors[name] = editor;
                var validationBlock = new TextBlock
                {
                    Text = string.Empty,
                    IsVisible = false,
                    Foreground = Brushes.Red
                };
                AutomationProperties.SetLiveSetting(validationBlock, AutomationLiveSetting.Polite);
                validationErrors[name] = validationBlock;
                fieldContainer.Children.Add(validationBlock);
                AddFieldContainer(field, fieldContainer, targetPanel, targetGrid);
            }

            MainActivity.FilePicked += (name, fileJson) =>
            {
                if (!fileFieldButtons.TryGetValue(name, out var button)) return;
                button.Tag = JsonDocument.Parse(fileJson).RootElement.Clone();
                var files = JsonSerializer.Deserialize<JsonElement[]>(fileJson) ?? Array.Empty<JsonElement>();
                button.Content = files.Length == 0 ? "Choose file" : string.Join(", ", files.Select(file => file.TryGetProperty("fileName", out var fileName) ? fileName.GetString() : "upload"));
                DispatchFileSelection(name, fileJson);
            };

            var actions = new WrapPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            if (request.TryGetProperty("buttons", out var buttonArray) && buttonArray.ValueKind == JsonValueKind.Array)
            {
                foreach (var buttonValue in buttonArray.EnumerateArray())
                {
                    if (buttonValue.TryGetProperty("visible", out var visible) && visible.ValueKind == JsonValueKind.False)
                        continue;
                    var buttonName = buttonValue.GetProperty("name").GetString() ?? string.Empty;
                    var buttonLabel = buttonValue.TryGetProperty("label", out var buttonLabelValue) ? buttonLabelValue.GetString() ?? buttonName : buttonName;
                    var buttonIcon = buttonValue.TryGetProperty("icon", out var buttonIconValue) ? buttonIconValue.GetString() ?? string.Empty : string.Empty;
                    var buttonImage = buttonValue.TryGetProperty("image", out var buttonImageValue) ? buttonImageValue.GetString() ?? string.Empty : string.Empty;
                    var cornerRadius = buttonValue.TryGetProperty("cornerRadius", out var cornerRadiusValue) && cornerRadiusValue.TryGetDouble(out var radius) ? radius : 0;
                    var actionButton = new Avalonia.Controls.Button { Content = CreateButtonContent(buttonIcon, buttonImage, buttonLabel), Tag = new[] { buttonIcon, buttonImage }, MinWidth = 100, CornerRadius = new CornerRadius(cornerRadius) };
                    if (buttonValue.TryGetProperty("width", out var buttonWidthValue) && buttonWidthValue.ValueKind == JsonValueKind.Number && buttonWidthValue.TryGetDouble(out var buttonWidth)) actionButton.Width = buttonWidth;
                    if (buttonValue.TryGetProperty("height", out var buttonHeightValue) && buttonHeightValue.ValueKind == JsonValueKind.Number && buttonHeightValue.TryGetDouble(out var buttonHeight)) actionButton.Height = buttonHeight;
                    if (buttonValue.TryGetProperty("fontSize", out var buttonFontSizeValue) && buttonFontSizeValue.ValueKind == JsonValueKind.Number && buttonFontSizeValue.TryGetDouble(out var buttonFontSize)) actionButton.FontSize = buttonFontSize;
                    if (buttonValue.TryGetProperty("font", out var buttonFontValue) && buttonFontValue.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(buttonFontValue.GetString())) actionButton.FontFamily = new FontFamily(buttonFontValue.GetString()!);
                    actionButton.IsEnabled = !buttonValue.TryGetProperty("enabled", out var buttonEnabled) || buttonEnabled.ValueKind != JsonValueKind.False;
                    var buttonId = buttonValue.TryGetProperty("id", out var buttonIdValue) ? buttonIdValue.GetString() ?? string.Empty : string.Empty;
                    buttonParentIds[buttonName] = buttonValue.TryGetProperty("parentId", out var buttonParentValue) ? buttonParentValue.GetString() ?? string.Empty : string.Empty;
                    buttonOwnEnabled[buttonName] = !buttonValue.TryGetProperty("enabled", out var ownButtonEnabled) || ownButtonEnabled.ValueKind != JsonValueKind.False;
                    buttonOwnVisible[buttonName] = !buttonValue.TryGetProperty("visible", out var ownButtonVisible) || ownButtonVisible.ValueKind != JsonValueKind.False;
                    var buttonAncestorEnabled = true;
                    var buttonAncestorVisible = true;
                    for (var ancestorId = buttonParentIds[buttonName]; ancestorId.Length > 0 && componentGrids.TryGetValue(ancestorId, out var ancestorGrid);)
                    {
                        buttonAncestorEnabled &= ancestorGrid.IsEnabled;
                        buttonAncestorVisible &= ancestorGrid.IsVisible;
                        if (!gridParentIds.TryGetValue(ancestorId, out var parentGridId)) break;
                        ancestorId = parentGridId;
                    }
                    actionButton.IsEnabled = buttonOwnEnabled[buttonName] && buttonAncestorEnabled;
                    actionButton.IsVisible = buttonOwnVisible[buttonName] && buttonAncestorVisible;
                    actionButtons[buttonName] = actionButton;
                    void WireButtonEvent(string property, Action attach)
                    {
                        if (buttonValue.TryGetProperty(property, out var handler) && handler.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(handler.GetString())) attach();
                    }
                    WireButtonEvent("onDoubleClick", () => actionButton.AddHandler(InputElement.DoubleTappedEvent, (_, _) => DispatchComponentEvent(buttonName, "doubleclick", actionButton)));
                    WireButtonEvent("onRightClick", () =>
                    {
                        InputElement.SetIsHoldingEnabled(actionButton, true);
                        actionButton.AddHandler(InputElement.HoldingEvent, (_, args) => { if (args.HoldingState == HoldingState.Completed) DispatchComponentEvent(buttonName, "rightclick", actionButton); });
                    });
                    WireButtonEvent("onFocus", () => actionButton.GotFocus += (_, _) => DispatchComponentEvent(buttonName, "focus", actionButton));
                    WireButtonEvent("onBlur", () => actionButton.LostFocus += (_, _) => DispatchComponentEvent(buttonName, "blur", actionButton));
                    WireButtonEvent("onKeyDown", () => actionButton.AddHandler(InputElement.KeyDownEvent, (_, args) => DispatchComponentEvent(buttonName, "keydown", actionButton, args)));
                    WireButtonEvent("onKeyUp", () => actionButton.AddHandler(InputElement.KeyUpEvent, (_, args) => DispatchComponentEvent(buttonName, "keyup", actionButton, args)));
                    actionButton.Click += (_, _) =>
                    {
                        if (eventCallback is null) return;
                        try
                        {
                            var submitted = editors.ToDictionary(pair => pair.Key, pair => GetEditorValue(pair.Value), StringComparer.OrdinalIgnoreCase);
                            foreach (var hidden in hiddenValues) submitted[hidden.Key] = hidden.Value;
                            var submittedValues = JsonSerializer.Serialize(submitted);
                            var hasClickHandler = buttonValue.TryGetProperty("onClick", out var onClickValue) && !string.IsNullOrWhiteSpace(onClickValue.GetString());
                            var actionState = eventCallback((hasClickHandler ? "click:" : "button:") + buttonName, submittedValues);
                            ApplyActionState(actionState, editors, mediaControls, progressControls, validationErrors, fieldContainers, fieldLabels, actionButtons, componentGrids, gridDefinitions, gridParentIds, fieldParentIds, fieldOwnEnabled, fieldOwnVisible, buttonParentIds, buttonOwnEnabled, buttonOwnVisible, tabControl);
                        }
                        catch (Exception exception)
                        {
                            Log.Error("XPScript", "UIForm button '" + buttonName + "' callback failed: " + exception);
                            if (AndroidDebugMode.Enabled)
                                Log.Error("XPScript", "XPSCRIPT-DEBUG-DUMP=" + exception);
                        }
                    };
                    actions.Children.Add(actionButton);
                    if (buttonParentIds[buttonName].Length > 0 && componentPanels.TryGetValue(buttonParentIds[buttonName], out var buttonParentPanel))
                        buttonParentPanel.Children.Add(actionButton);
                    else if (buttonParentIds[buttonName].Length > 0 && componentGrids.TryGetValue(buttonParentIds[buttonName], out var buttonParentGrid))
                    {
                        var parentColumns = gridColumnCounts.GetValueOrDefault(buttonParentIds[buttonName], 1);
                        var row = buttonValue.TryGetProperty("layoutRow", out var buttonRowValue) && buttonRowValue.TryGetInt32(out var configuredButtonRow) ? Math.Max(0, configuredButtonRow - 1) : buttonParentGrid.RowDefinitions.Count;
                        var column = buttonValue.TryGetProperty("layoutColumn", out var buttonColumnValue) && buttonColumnValue.TryGetInt32(out var configuredButtonColumn) ? Math.Clamp(configuredButtonColumn - 1, 0, parentColumns - 1) : 0;
                        var columnSpan = buttonValue.TryGetProperty("columnSpan", out var buttonColumnSpanValue) && buttonColumnSpanValue.TryGetInt32(out var configuredButtonColumnSpan) ? Math.Clamp(configuredButtonColumnSpan, 1, parentColumns - column) : parentColumns;
                        var rowSpan = buttonValue.TryGetProperty("rowSpan", out var buttonRowSpanValue) && buttonRowSpanValue.TryGetInt32(out var configuredButtonRowSpan) ? Math.Max(1, configuredButtonRowSpan) : 1;
                        while (buttonParentGrid.RowDefinitions.Count < row + rowSpan) buttonParentGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                        Grid.SetRow(actionButton, row);
                        Grid.SetColumn(actionButton, column);
                        Grid.SetColumnSpan(actionButton, columnSpan);
                        Grid.SetRowSpan(actionButton, rowSpan);
                        buttonParentGrid.Children.Add(actionButton);
                    }
                }
            }

            var cancel = new Avalonia.Controls.Button { Content = "Cancel", MinWidth = 100 };
            var ok = new Avalonia.Controls.Button { Content = "OK", MinWidth = 100 };
            if (request.TryGetProperty("defaultButtonCornerRadius", out var defaultButtonCornerRadiusValue) &&
                defaultButtonCornerRadiusValue.ValueKind == JsonValueKind.Number &&
                defaultButtonCornerRadiusValue.TryGetDouble(out var defaultButtonRadius))
            {
                cancel.CornerRadius = new CornerRadius(defaultButtonRadius);
                ok.CornerRadius = new CornerRadius(defaultButtonRadius);
            }
            actions.Children.Add(cancel);
            actions.Children.Add(ok);
            panel.Children.Add(actions);
            MainView.Current!.ShowForm(new ScrollViewer { Content = panel });

            var initialFocus = request.TryGetProperty("initialFocus", out var initialFocusValue) ? initialFocusValue.GetString() ?? string.Empty : string.Empty;
            if (initialFocus.Length > 0 && editors.TryGetValue(initialFocus, out var initialEditor) && initialEditor.IsEnabled && initialEditor.Focusable)
                initialEditor.Focus();
            else
                editors.Values.FirstOrDefault(editor => editor.IsVisible && editor.IsEnabled && editor.Focusable && editor.IsTabStop)?.Focus();

            cancel.Click += (_, _) =>
            {
                DisposeMediaControls();
                MainView.Current?.RestoreHome();
                completion.TrySetResult(JsonSerializer.Serialize(new { result = "Cancel", values = new { } }));
            };

            ok.Click += (_, _) =>
            {
                var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (var pair in editors)
                    values[pair.Key] = GetEditorValue(pair.Value);
                foreach (var hidden in hiddenValues)
                    values[hidden.Key] = hidden.Value;

                var submittedValues = JsonSerializer.Serialize(values);
                if (eventCallback is not null)
                {
                    try
                    {
                        var state = eventCallback("submit:OK", submittedValues);
                        using var action = JsonDocument.Parse(state);
                        var hasValidationErrors = ApplyActionState(state, editors, mediaControls, progressControls, validationErrors, fieldContainers, fieldLabels, actionButtons, componentGrids, gridDefinitions, gridParentIds, fieldParentIds, fieldOwnEnabled, fieldOwnVisible, buttonParentIds, buttonOwnEnabled, buttonOwnVisible, tabControl);
                        if (!action.RootElement.TryGetProperty("accepted", out var accepted) || accepted.ValueKind != JsonValueKind.True)
                        {
                            if (hasValidationErrors && focusFirstError)
                            {
                                foreach (var field in fields)
                                {
                                    var fieldName = field.GetProperty("name").GetString() ?? string.Empty;
                                    if (fieldName.Length == 0 || !validationErrors.TryGetValue(fieldName, out var errorBlock) || !errorBlock.IsVisible) continue;
                                    if (editors.TryGetValue(fieldName, out var invalidEditor) && invalidEditor.IsVisible && invalidEditor.IsEnabled && invalidEditor.Focusable)
                                        invalidEditor.Focus();
                                    break;
                                }
                            }
                            return;
                        }
                    }
                    catch (Exception exception)
                    {
                        DisposeMediaControls();
                        MainView.Current?.RestoreHome();
                        completion.TrySetException(exception);
                        return;
                    }
                }

                DisposeMediaControls();
                MainView.Current?.RestoreHome();
                completion.TrySetResult(JsonSerializer.Serialize(new { result = "OK", values }));
            };
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            // Entry-point code may run on Android's UI thread. Keep a nested
            // dispatcher frame so Avalonia can render and process buttons while
            // the XPScript call waits for OK/Cancel.
            Show();
            var frame = new DispatcherFrame();
            completion.Task.ContinueWith(_ => Dispatcher.UIThread.Post(() => frame.Continue = false), TaskScheduler.Default);
            Dispatcher.UIThread.PushFrame(frame);
            return completion.Task.GetAwaiter().GetResult();
        }
        Dispatcher.UIThread.Post(() =>
        {
            try { Show(); }
            catch (Exception exception) { completion.TrySetException(exception); }
        });

        return completion.Task.GetAwaiter().GetResult();
    }

    private static bool ApplyActionState(
        string actionStateJson,
        Dictionary<string, Control> editors,
        Dictionary<string, Control> mediaControls,
        Dictionary<string, Avalonia.Controls.ProgressBar> progressControls,
        Dictionary<string, TextBlock> validationErrors,
        Dictionary<string, Control> fieldContainers,
        Dictionary<string, TextBlock> fieldLabels,
        Dictionary<string, Avalonia.Controls.Button> actionButtons,
        Dictionary<string, Grid> componentGrids,
        Dictionary<string, JsonElement> gridDefinitions,
        Dictionary<string, string> gridParentIds,
        Dictionary<string, string> fieldParentIds,
        Dictionary<string, bool> fieldOwnEnabled,
        Dictionary<string, bool> fieldOwnVisible,
        Dictionary<string, string> buttonParentIds,
        Dictionary<string, bool> buttonOwnEnabled,
        Dictionary<string, bool> buttonOwnVisible,
        TabControl? tabControl)
    {
        if (string.IsNullOrWhiteSpace(actionStateJson)) return false;
        var hasValidationErrors = false;
        using var document = JsonDocument.Parse(actionStateJson);
        var root = document.RootElement;
        if (root.TryGetProperty("grids", out var grids) && grids.ValueKind == JsonValueKind.Array)
        {
            foreach (var gridDefinition in grids.EnumerateArray())
            {
                var gridId = gridDefinition.TryGetProperty("id", out var idValue) ? idValue.GetString() ?? string.Empty : string.Empty;
                if (gridId.Length == 0 || !componentGrids.TryGetValue(gridId, out var grid)) continue;
                grid.IsEnabled = !gridDefinition.TryGetProperty("enabled", out var enabledValue) || enabledValue.ValueKind != JsonValueKind.False;
                grid.IsVisible = !gridDefinition.TryGetProperty("visible", out var visibleValue) || visibleValue.ValueKind != JsonValueKind.False;
                if (gridDefinition.TryGetProperty("width", out var widthValue) && widthValue.ValueKind == JsonValueKind.Number && widthValue.TryGetDouble(out var width)) grid.Width = width;
                if (gridDefinition.TryGetProperty("height", out var heightValue) && heightValue.ValueKind == JsonValueKind.Number && heightValue.TryGetDouble(out var height)) grid.Height = height;
                if (gridDefinitions.TryGetValue(gridId, out var originalDefinition))
                {
                    var font = gridDefinition.TryGetProperty("font", out var fontValue) && fontValue.ValueKind == JsonValueKind.String ? fontValue.GetString() : originalDefinition.TryGetProperty("font", out var originalFont) ? originalFont.GetString() : null;
                    var fontSize = gridDefinition.TryGetProperty("fontSize", out var fontSizeValue) && fontSizeValue.ValueKind == JsonValueKind.Number ? fontSizeValue.GetDouble() : originalDefinition.TryGetProperty("fontSize", out var originalFontSize) && originalFontSize.ValueKind == JsonValueKind.Number ? originalFontSize.GetDouble() : 0;
                    foreach (var child in grid.Children.OfType<TemplatedControl>())
                    {
                        if (!string.IsNullOrWhiteSpace(font)) child.FontFamily = new FontFamily(font);
                        if (fontSize > 0) child.FontSize = fontSize;
                    }
                }
            }
        }
        bool IsEnabledThroughAncestors(string parentId)
        {
            for (var id = parentId; id.Length > 0 && componentGrids.TryGetValue(id, out var ancestor); id = gridParentIds.TryGetValue(id, out var next) ? next : string.Empty)
                if (!ancestor.IsEnabled) return false;
            return true;
        }
        bool IsVisibleThroughAncestors(string parentId)
        {
            for (var id = parentId; id.Length > 0 && componentGrids.TryGetValue(id, out var ancestor); id = gridParentIds.TryGetValue(id, out var next) ? next : string.Empty)
                if (!ancestor.IsVisible) return false;
            return true;
        }
        foreach (var (name, fieldContainer) in fieldContainers)
        {
            fieldContainer.IsVisible = fieldOwnVisible.GetValueOrDefault(name, true) && IsVisibleThroughAncestors(fieldParentIds.GetValueOrDefault(name, string.Empty));
            if (editors.TryGetValue(name, out var editor))
                editor.IsEnabled = fieldOwnEnabled.GetValueOrDefault(name, true) && IsEnabledThroughAncestors(fieldParentIds.GetValueOrDefault(name, string.Empty));
        }
        foreach (var (name, actionButton) in actionButtons)
        {
            actionButton.IsVisible = buttonOwnVisible.GetValueOrDefault(name, true) && IsVisibleThroughAncestors(buttonParentIds.GetValueOrDefault(name, string.Empty));
            actionButton.IsEnabled = buttonOwnEnabled.GetValueOrDefault(name, true) && IsEnabledThroughAncestors(buttonParentIds.GetValueOrDefault(name, string.Empty));
        }
        if (root.TryGetProperty("mediaCommands", out var mediaCommands) && mediaCommands.ValueKind == JsonValueKind.Array)
        {
            foreach (var command in mediaCommands.EnumerateArray())
            {
                var name = command.TryGetProperty("name", out var nameValue) ? nameValue.GetString() ?? string.Empty : string.Empty;
                var operation = command.TryGetProperty("command", out var operationValue) ? operationValue.GetString() ?? string.Empty : string.Empty;
                if (!mediaControls.TryGetValue(name, out var mediaControl)) continue;
                switch (operation.ToLowerInvariant())
                {
                    case "play" when mediaControl is GeneratedAndroidVideoControl video: video.Play(); break;
                    case "pause" when mediaControl is GeneratedAndroidVideoControl video: video.Pause(); break;
                    case "stop" when mediaControl is GeneratedAndroidVideoControl video: video.Stop(); break;
                    case "play" when mediaControl is GeneratedAndroidAudioControl audio: audio.Play(); break;
                    case "pause" when mediaControl is GeneratedAndroidAudioControl audio: audio.Pause(); break;
                    case "stop" when mediaControl is GeneratedAndroidAudioControl audio: audio.Stop(); break;
                }
            }
        }
        if (tabControl is not null && root.TryGetProperty("activeTab", out var activeTabElement))
        {
            var activeTab = activeTabElement.GetString() ?? string.Empty;
            var items = tabControl.ItemsSource?.Cast<TabItem>().ToList() ?? new List<TabItem>();
            var selected = items.FindIndex(item => string.Equals(item.Tag?.ToString(), activeTab, StringComparison.OrdinalIgnoreCase));
            if (selected >= 0) tabControl.SelectedIndex = selected;
        }
        if (root.TryGetProperty("fields", out var fields) && fields.ValueKind == JsonValueKind.Array)
        {
            foreach (var field in fields.EnumerateArray())
            {
                var name = field.TryGetProperty("name", out var nameValue) ? nameValue.GetString() ?? string.Empty : string.Empty;
                if (name.Length == 0) continue;
                if (progressControls.TryGetValue(name, out var progressControl))
                {
                    var type = field.TryGetProperty("type", out var typeValue) ? typeValue.GetString() ?? string.Empty : string.Empty;
                    if (type == "ProgressBar")
                    {
                        if (field.TryGetProperty("progressValue", out var progressValue) && progressValue.TryGetDouble(out var progress))
                            progressControl.Value = Math.Clamp(progress, 0, 1);
                        if (field.TryGetProperty("progressIndeterminate", out var indeterminate))
                            progressControl.IsIndeterminate = indeterminate.ValueKind == JsonValueKind.True;
                    }
                    else if (type == "ActivityIndicator" && field.TryGetProperty("activityRunning", out var running))
                    {
                        progressControl.IsVisible = running.ValueKind != JsonValueKind.False;
                    }
                    continue;
                }
                if (!editors.TryGetValue(name, out var editor)) continue;
                var displayOnly = field.TryGetProperty("isDisplayOnly", out var displayOnlyValue) && displayOnlyValue.ValueKind == JsonValueKind.True;
                if (field.TryGetProperty("accessibilityHidden", out var accessibilityHiddenValue))
                {
                    var hidden = accessibilityHiddenValue.ValueKind == JsonValueKind.True;
                    editor.Focusable = !hidden && (!field.TryGetProperty("focusable", out var focusableValue) || focusableValue.ValueKind != JsonValueKind.False);
                    editor.IsTabStop = !hidden && (!field.TryGetProperty("isTabStop", out var tabStopValue) || tabStopValue.ValueKind != JsonValueKind.False);
                    if (displayOnly) { editor.Focusable = false; editor.IsTabStop = false; }
                    AutomationProperties.SetAccessibilityView(editor, hidden ? AccessibilityView.Raw : AccessibilityView.Default);
                    if (displayOnly && !hidden && !field.TryGetProperty("accessibleName", out _)) AutomationProperties.SetName(editor, string.Empty);
                }
                if (field.TryGetProperty("tabIndex", out var updatedTabIndex) && updatedTabIndex.TryGetInt32(out var tabIndex)) editor.TabIndex = tabIndex;
                if (field.TryGetProperty("accessibleName", out var updatedAccessibleName) && updatedAccessibleName.ValueKind == JsonValueKind.String)
                    AutomationProperties.SetName(editor, updatedAccessibleName.GetString() ?? string.Empty);
                if (field.TryGetProperty("accessibleDescription", out var updatedAccessibleDescription) || field.TryGetProperty("accessibleHelpText", out _))
                {
                    var description = updatedAccessibleDescription.ValueKind == JsonValueKind.String ? updatedAccessibleDescription.GetString() : string.Empty;
                    var helpText = field.TryGetProperty("accessibleHelpText", out var updatedAccessibleHelpText) && updatedAccessibleHelpText.ValueKind == JsonValueKind.String ? updatedAccessibleHelpText.GetString() : string.Empty;
                    AutomationProperties.SetHelpText(editor, string.Join(" ", new[] { description, helpText }.Where(value => !string.IsNullOrWhiteSpace(value))));
                }
                if (field.TryGetProperty("required", out var updatedRequired))
                    AutomationProperties.SetIsRequiredForForm(editor, updatedRequired.ValueKind == JsonValueKind.True);
                if (field.TryGetProperty("accessibleLive", out var updatedAccessibleLive) && updatedAccessibleLive.ValueKind == JsonValueKind.String)
                    AutomationProperties.SetLiveSetting(editor, ParseLiveSetting(updatedAccessibleLive.GetString()));
                if (field.TryGetProperty("accessKey", out var updatedAccessKey) && updatedAccessKey.ValueKind == JsonValueKind.String)
                    AutomationProperties.SetAccessKey(editor, updatedAccessKey.GetString() ?? string.Empty);
                if (field.TryGetProperty("hotKey", out var updatedHotKey) && updatedHotKey.ValueKind == JsonValueKind.String)
                    AutomationProperties.SetAcceleratorKey(editor, updatedHotKey.GetString() ?? string.Empty);
                if (editor is GeneratedAndroidCarouselControl carousel && field.TryGetProperty("carouselIndex", out var carouselIndexValue) && carouselIndexValue.TryGetInt32(out var carouselIndex))
                    carousel.CurrentIndex = carouselIndex;
                var validationError = field.TryGetProperty("validationError", out var validationValue)
                    ? validationValue.GetString() ?? string.Empty
                    : string.Empty;
                if (fieldLabels.TryGetValue(name, out var labelBlock) && field.TryGetProperty("label", out var labelValue))
                {
                    labelBlock.Text = labelValue.GetString() ?? string.Empty;
                    if (editors.TryGetValue(name, out var labeledEditor)) AutomationProperties.SetName(labeledEditor, labelBlock.Text);
                    else if (progressControls.TryGetValue(name, out var labeledProgress)) AutomationProperties.SetName(labeledProgress, labelBlock.Text);
                }
                if (field.TryGetProperty("placeholder", out var placeholderValue) && placeholderValue.ValueKind == JsonValueKind.String && editor is TextBox textEditor)
                    textEditor.PlaceholderText = placeholderValue.GetString() ?? string.Empty;
                SetTemporalBounds(editor, field);
                if (editor is ListBox && field.TryGetProperty("listViewRows", out var updatedRows) && updatedRows.ValueKind == JsonValueKind.Array &&
                    fieldContainers.TryGetValue(name, out var listViewContainer))
                {
                    var updatedRowSnapshot = updatedRows.EnumerateArray().Select(row => row.Clone()).ToArray();
                    var listView = (listViewContainer as Panel)?.Children.OfType<ListBox>().FirstOrDefault();
                    if (listView is not null)
                    {
                        var selectedIndexes = field.TryGetProperty("selectedIndexes", out var patchedIndexes) && patchedIndexes.ValueKind == JsonValueKind.Array
                            ? patchedIndexes.EnumerateArray().Where(index => index.TryGetInt32(out _)).Select(index => index.GetInt32()).ToArray()
                            : listView.SelectedItems?.Cast<int>().ToArray() ?? Array.Empty<int>();
                        var rowCount = updatedRowSnapshot.Length;
                        listView.Tag = updatedRowSnapshot;
                        listView.ItemsSource = Enumerable.Range(0, rowCount).ToArray();
                        listView.SelectedItems?.Clear();
                        foreach (var selectedIndex in selectedIndexes.Where(index => index >= 0 && index < rowCount))
                            listView.SelectedItems?.Add(selectedIndex);
                    }
                    var emptyState = (listViewContainer as Panel)?.Children.OfType<TextBlock>().FirstOrDefault(item => item.Tag?.ToString() == "xps-listview-empty");
                    if (emptyState is not null) emptyState.IsVisible = updatedRows.GetArrayLength() == 0;
                }
                if (fieldContainers.TryGetValue(name, out var hintContainer) && field.TryGetProperty("tooltip", out var tooltipValue) && tooltipValue.ValueKind == JsonValueKind.String)
                    ToolTip.SetTip(hintContainer, string.IsNullOrWhiteSpace(tooltipValue.GetString()) ? null : tooltipValue.GetString());
                if (fieldContainers.TryGetValue(name, out var fieldContainer))
                    fieldContainer.IsVisible = fieldOwnVisible.GetValueOrDefault(name, true) && IsVisibleThroughAncestors(fieldParentIds.GetValueOrDefault(name, string.Empty));
                var enabledState = !field.TryGetProperty("enabled", out var enabled) || enabled.ValueKind != JsonValueKind.False;
                var readOnlyState = field.TryGetProperty("readOnly", out var readOnly) && readOnly.ValueKind == JsonValueKind.True;
                fieldOwnEnabled[name] = enabledState;
                if (field.TryGetProperty("visible", out var updatedVisible)) fieldOwnVisible[name] = updatedVisible.ValueKind != JsonValueKind.False;
                editor.IsEnabled = fieldOwnEnabled[name] && IsEnabledThroughAncestors(fieldParentIds.GetValueOrDefault(name, string.Empty));
                ApplyEditorReadOnly(editor, readOnlyState);
                if (field.TryGetProperty("options", out var optionValues) && optionValues.ValueKind == JsonValueKind.Array)
                    ApplyEditorOptions(editor, optionValues.EnumerateArray().Select(option => option.ValueKind == JsonValueKind.Object
                        ? new ChoiceItem(option.TryGetProperty("text", out var text) ? text.GetString() ?? string.Empty : option.TryGetProperty("tag", out var tag) ? tag.GetString() ?? string.Empty : string.Empty,
                            option.TryGetProperty("value", out var optionValue) ? optionValue.ToString() : string.Empty)
                        : new ChoiceItem(option.GetString() ?? string.Empty, option.GetString() ?? string.Empty)).ToArray());
                if (validationError.Length == 0)
                {
                if (field.TryGetProperty("values", out var values) && values.ValueKind == JsonValueKind.Array)
                        SetEditorValues(editor, values);
                    else if (field.TryGetProperty("value", out var value) && value.ValueKind != JsonValueKind.Null)
                        SetEditorValue(editor, value);
                }
                ClampTemporalEditorToBounds(editor);
                if (validationErrors.TryGetValue(name, out var validationBlock))
                {
                    validationBlock.Text = validationError;
                    validationBlock.IsVisible = validationError.Length > 0;
                    AutomationProperties.SetName(validationBlock, validationError.Length == 0 ? string.Empty : "Validation error: " + validationError);
                    AutomationProperties.SetHelpText(validationBlock, validationError);
                    if (editors.TryGetValue(name, out var validationEditor))
                        AutomationProperties.SetHelpText(validationEditor, validationError);
                }
                if (validationError.Length > 0)
                    hasValidationErrors = true;
            }
        }
        if (root.TryGetProperty("buttons", out var buttons) && buttons.ValueKind == JsonValueKind.Array)
        {
            foreach (var button in buttons.EnumerateArray())
            {
                var buttonName = button.TryGetProperty("name", out var nameValue) ? nameValue.GetString() ?? string.Empty : string.Empty;
                if (buttonName.Length == 0 || !actionButtons.TryGetValue(buttonName, out var actionButton)) continue;
                if (button.TryGetProperty("label", out var labelValue))
                {
                    var label = labelValue.GetString() ?? buttonName;
                    var content = actionButton.Tag as string[] ?? Array.Empty<string>();
                    actionButton.Content = CreateButtonContent(content.ElementAtOrDefault(0) ?? string.Empty, content.ElementAtOrDefault(1) ?? string.Empty, label);
                }
                if (button.TryGetProperty("visible", out var visibleValue))
                    buttonOwnVisible[buttonName] = visibleValue.ValueKind != JsonValueKind.False;
                if (button.TryGetProperty("enabled", out var enabledValue))
                    buttonOwnEnabled[buttonName] = enabledValue.ValueKind != JsonValueKind.False;
                actionButton.IsVisible = buttonOwnVisible.GetValueOrDefault(buttonName, true) && IsVisibleThroughAncestors(buttonParentIds.GetValueOrDefault(buttonName, string.Empty));
                actionButton.IsEnabled = buttonOwnEnabled.GetValueOrDefault(buttonName, true) && IsEnabledThroughAncestors(buttonParentIds.GetValueOrDefault(buttonName, string.Empty));
            }
        }
        if (root.TryGetProperty("navigation", out var navigation) && navigation.ValueKind == JsonValueKind.Object)
            Log.Info("XPScript", "UIForm navigation requested: " + navigation);
        return hasValidationErrors;
    }

    private static void ApplyEditorReadOnly(Control editor, bool readOnly)
    {
        if (editor is TextBox textBox)
        {
            textBox.IsReadOnly = readOnly;
            return;
        }
        if (readOnly)
            editor.IsEnabled = false;
    }

    private static AutomationLiveSetting ParseLiveSetting(string? value)
        => value?.Trim().ToLowerInvariant() switch
        {
            "polite" => AutomationLiveSetting.Polite,
            "assertive" => AutomationLiveSetting.Assertive,
            _ => AutomationLiveSetting.Off
        };

    private static void ApplyEditorOptions(Control editor, IReadOnlyList<ChoiceItem> options)
    {
        if (editor is ComboBox comboBox)
        {
            comboBox.ItemsSource = options.ToArray();
            if (comboBox.SelectedItem is ChoiceItem selected)
                comboBox.SelectedItem = options.FirstOrDefault(option => option.Value.Equals(selected.Value, StringComparison.Ordinal));
        }
        else if (editor is ListBox listBox)
        {
            var selected = listBox.SelectedItems?.Cast<ChoiceItem>().Select(option => option.Value).ToArray() ?? Array.Empty<string>();
            listBox.ItemsSource = options.ToArray();
            if (listBox.SelectionMode.HasFlag(SelectionMode.Multiple))
                foreach (var option in options.Where(option => selected.Contains(option.Value, StringComparer.Ordinal))) listBox.SelectedItems?.Add(option);
            else
                listBox.SelectedItem = options.FirstOrDefault(option => selected.Contains(option.Value, StringComparer.Ordinal));
        }
        else if (editor is StackPanel radioPanel)
        {
            var selected = radioPanel.Children.OfType<Control>()
                .Where(control => control is Avalonia.Controls.RadioButton { IsChecked: true } or Avalonia.Controls.CheckBox { IsChecked: true })
                .Select(control => control.Tag?.ToString() ?? string.Empty)
                .ToArray();
            radioPanel.Children.Clear();
            var groupName = Guid.NewGuid().ToString("N");
            foreach (var option in options)
            {
                if (radioPanel.Tag?.ToString() == "checkboxes")
                    radioPanel.Children.Add(new Avalonia.Controls.CheckBox { Content = option.Text, Tag = option.Value, IsChecked = selected.Contains(option.Value, StringComparer.Ordinal) });
                else
                    radioPanel.Children.Add(new Avalonia.Controls.RadioButton { Content = option.Text, Tag = option.Value, GroupName = groupName, IsChecked = selected.Contains(option.Value, StringComparer.Ordinal) });
            }
        }
    }

    private static ComboBox CreateChoiceComboBox(JsonElement field, bool editable)
    {
        var choices = ReadChoiceItems(field);
        var combo = new ComboBox { ItemsSource = choices, IsEditable = editable };
        combo.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<ChoiceItem>((item, _) => new TextBlock { Text = item?.Text ?? string.Empty, Margin = new Thickness(6) }, true);
        var selectedValue = field.TryGetProperty("value", out var value) ? value.ToString() : string.Empty;
        combo.SelectedItem = choices.FirstOrDefault(option => option.Value.Equals(selectedValue, StringComparison.Ordinal));
        if (editable && combo.SelectedItem is ChoiceItem selected) combo.Text = selected.Text;
        return combo;
    }

    private static Control CreateChoiceEditor(JsonElement field, bool multiple, bool radio, bool checkBoxes = false)
    {
        var choices = ReadChoiceItems(field);
        var selected = field.TryGetProperty("values", out var selectedValues) && selectedValues.ValueKind == JsonValueKind.Array
            ? selectedValues.EnumerateArray().Select(value => value.ToString()).ToArray()
            : field.TryGetProperty("value", out var selectedValue) && selectedValue.ValueKind != JsonValueKind.Null
                ? new[] { selectedValue.ToString() }
                : Array.Empty<string>();
        if (radio || checkBoxes)
        {
            var panel = new StackPanel { Spacing = 6, Tag = checkBoxes ? "checkboxes" : "radios" };
            var groupName = Guid.NewGuid().ToString("N");
            foreach (var choice in choices)
            {
                if (checkBoxes)
                    panel.Children.Add(new Avalonia.Controls.CheckBox { Content = choice.Text, Tag = choice.Value, IsChecked = selected.Contains(choice.Value, StringComparer.Ordinal) });
                else
                    panel.Children.Add(new Avalonia.Controls.RadioButton { Content = choice.Text, Tag = choice.Value, GroupName = groupName, IsChecked = selected.Contains(choice.Value, StringComparer.Ordinal) });
            }
            return panel;
        }

        var list = new ListBox { ItemsSource = choices, SelectionMode = multiple ? SelectionMode.Multiple | SelectionMode.Toggle : SelectionMode.Single, MinHeight = 112 };
        list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<ChoiceItem>((item, _) => new TextBlock { Text = item?.Text ?? string.Empty, Margin = new Thickness(6) }, true);
        if (multiple)
            foreach (var choice in choices.Where(choice => selected.Contains(choice.Value, StringComparer.Ordinal))) list.SelectedItems?.Add(choice);
        else
            list.SelectedItem = choices.FirstOrDefault(choice => selected.Contains(choice.Value, StringComparer.Ordinal));
        return list;
    }

    private static ChoiceItem[] ReadChoiceItems(JsonElement field)
        => field.TryGetProperty("options", out var options) && options.ValueKind == JsonValueKind.Array
            ? options.EnumerateArray().Select(option => option.ValueKind == JsonValueKind.Object
                ? new ChoiceItem(option.TryGetProperty("text", out var text) ? text.GetString() ?? string.Empty : option.TryGetProperty("tag", out var tag) ? tag.GetString() ?? string.Empty : string.Empty,
                    option.TryGetProperty("value", out var value) ? value.ToString() : string.Empty)
                : new ChoiceItem(option.GetString() ?? string.Empty, option.GetString() ?? string.Empty)).ToArray()
            : Array.Empty<ChoiceItem>();

    private static void SetEditorValues(Control editor, JsonElement values)
    {
        var selected = values.EnumerateArray().Select(item => item.ToString()).ToArray();
        if (editor is ListBox listBox)
        {
            listBox.SelectedItems?.Clear();
            if (listBox.ItemsSource is IEnumerable<ChoiceItem> choiceItems)
            {
                foreach (var choice in choiceItems.Where(choice => selected.Contains(choice.Value, StringComparer.Ordinal)))
                    listBox.SelectedItems?.Add(choice);
            }
            else if (listBox.ItemsSource is IEnumerable<string> options)
            {
                foreach (var option in options.Where(option => selected.Contains(option, StringComparer.Ordinal)))
                    listBox.SelectedItems?.Add(option);
            }
            return;
        }
        if (editor is not StackPanel panel) return;
        foreach (var checkBox in panel.Children.OfType<Avalonia.Controls.CheckBox>())
            checkBox.IsChecked = selected.Contains(checkBox.Tag?.ToString() ?? string.Empty, StringComparer.Ordinal);
    }

    private static void AddFieldContainer(JsonElement field, Control container, StackPanel targetPanel, Grid? targetGrid)
    {
        if (targetGrid is null)
        {
            targetPanel.Children.Add(container);
            return;
        }
        var row = field.TryGetProperty("layoutRow", out var rowValue) && rowValue.TryGetInt32(out var r) ? Math.Max(0, r - 1) : targetGrid.RowDefinitions.Count;
        var column = field.TryGetProperty("layoutColumn", out var columnValue) && columnValue.TryGetInt32(out var c) ? Math.Max(0, c - 1) : 0;
        var columnSpan = field.TryGetProperty("columnSpan", out var csValue) && csValue.TryGetInt32(out var cs) ? Math.Max(1, cs) : 1;
        var rowSpan = field.TryGetProperty("rowSpan", out var rsValue) && rsValue.TryGetInt32(out var rs) ? Math.Max(1, rs) : 1;
        while (targetGrid.RowDefinitions.Count < row + rowSpan) targetGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Grid.SetRow(container, row);
        Grid.SetColumn(container, column);
        Grid.SetColumnSpan(container, columnSpan);
        Grid.SetRowSpan(container, rowSpan);
        targetGrid.Children.Add(container);
    }

    private static Control CreateVideo(JsonElement field)
    {
        var view = new GeneratedAndroidVideoControl
        {
            MinHeight = 180,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        if (field.TryGetProperty("source", out var source) && source.ValueKind == JsonValueKind.String)
            view.Source = source.GetString() ?? string.Empty;
        return view;
    }

    private static Control CreateListViewControl(IReadOnlyList<JsonElement> rows, IReadOnlyList<string> columns, bool multiSelect, IReadOnlyList<int> selectedIndexes)
    {
        var panel = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 2 };
        var header = new Grid { ColumnSpacing = 8 };
        for (var index = 0; index < columns.Count; index++)
        {
            header.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var separator = columns[index].IndexOf('|');
            var label = separator >= 0 ? columns[index][(separator + 1)..] : columns[index];
            header.Children.Add(new TextBlock { Text = label, FontWeight = FontWeight.Bold, Margin = new Thickness(6) });
            Grid.SetColumn(header.Children[^1], index);
        }
        panel.Children.Add(header);
        var list = new ListBox
        {
            ItemsSource = Enumerable.Range(0, rows.Count).ToArray(),
            SelectionMode = multiSelect ? SelectionMode.Multiple | SelectionMode.Toggle : SelectionMode.Single,
            MinHeight = 112
        };
        list.Tag = rows.ToArray();
        list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<int>((index, _) =>
        {
            var rowPanel = new Grid { ColumnSpacing = 8 };
            for (var columnIndex = 0; columnIndex < columns.Count; columnIndex++)
            {
                rowPanel.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                var column = columns[columnIndex];
                var separator = column.IndexOf('|');
                var columnName = separator >= 0 ? column[..separator] : column;
                var currentRows = list.Tag as IReadOnlyList<JsonElement> ?? Array.Empty<JsonElement>();
                if (index >= 0 && index < currentRows.Count && currentRows[index].ValueKind == JsonValueKind.Object && currentRows[index].TryGetProperty(columnName, out var value))
                    rowPanel.Children.Add(new TextBlock { Text = value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.ToString(), Margin = new Thickness(6) });
                else
                    rowPanel.Children.Add(new TextBlock { Text = string.Empty, Margin = new Thickness(6) });
                Grid.SetColumn(rowPanel.Children[^1], columnIndex);
            }
            return rowPanel;
        }, true);
        var validIndexes = selectedIndexes.Where(index => index >= 0 && index < rows.Count).Distinct().ToArray();
        if (multiSelect)
        {
            foreach (var index in validIndexes) list.SelectedItems?.Add(index);
        }
        else if (validIndexes.Length > 0)
        {
            list.SelectedIndex = validIndexes[0];
        }
        Grid.SetRow(list, 1);
        panel.Children.Add(list);
        return panel;
    }

    private static Control CreateAudio(JsonElement field)
    {
        var audio = new GeneratedAndroidAudioControl();
        if (field.TryGetProperty("source", out var source) && source.ValueKind == JsonValueKind.String)
            audio.Source = source.GetString() ?? string.Empty;
        return audio;
    }

    private static Control CreateProgressBar(JsonElement field)
    {
        var progress = new Avalonia.Controls.ProgressBar { Minimum = 0, Maximum = 1, HorizontalAlignment = HorizontalAlignment.Stretch };
        if (field.TryGetProperty("progressValue", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var progressValue))
            progress.Value = Math.Clamp(progressValue, 0, 1);
        if (field.TryGetProperty("progressIndeterminate", out var indeterminate) && indeterminate.ValueKind == JsonValueKind.True)
            progress.IsIndeterminate = true;
        return progress;
    }

    private static Control CreateActivityIndicator(JsonElement field)
    {
        var progress = new Avalonia.Controls.ProgressBar { IsIndeterminate = true, HorizontalAlignment = HorizontalAlignment.Stretch };
        if (field.TryGetProperty("activityRunning", out var running) && running.ValueKind == JsonValueKind.False)
            progress.IsVisible = false;
        return progress;
    }

    private static Control CreateRadioGroup(IReadOnlyList<string> options)
    {
        var panel = new StackPanel { Spacing = 6 };
        var groupName = Guid.NewGuid().ToString("N");
        foreach (var option in options)
            panel.Children.Add(new Avalonia.Controls.RadioButton { Content = option, Tag = option, GroupName = groupName });
        return panel;
    }

    private static Control CreateRangeField(JsonElement field)
    {
        var minimum = ReadNumber(field, "minimum", 0);
        var maximum = ReadNumber(field, "maximum", 100);
        var step = ReadNumber(field, "step", 1);
        var slider = new Slider { Minimum = minimum, Maximum = maximum, TickFrequency = step, IsSnapToTickEnabled = true };
        if (field.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var current))
            slider.Value = Math.Clamp(current, minimum, maximum);
        return slider;
    }

    private static Control CreateNumberField(JsonElement field)
    {
        var minimum = ReadDecimal(field, "minimum", decimal.MinValue);
        var maximum = ReadDecimal(field, "maximum", decimal.MaxValue);
        if (maximum <= minimum && minimum < decimal.MaxValue) maximum = minimum + 1;
        if (maximum < minimum) minimum = maximum;
        var editor = new NumericUpDown
        {
            Minimum = minimum,
            Maximum = maximum,
            Increment = 1m,
            CornerRadius = new CornerRadius(field.TryGetProperty("cornerRadius", out var radius) && radius.TryGetDouble(out var value) ? value : 0)
        };
        if (field.TryGetProperty("value", out var currentValue) && currentValue.ValueKind == JsonValueKind.Number && currentValue.TryGetDecimal(out var current))
            editor.Value = Math.Clamp(current, editor.Minimum, editor.Maximum);
        return editor;
    }

    private static decimal ReadDecimal(JsonElement element, string propertyName, decimal fallback)
        => element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number)
            ? number
            : fallback;

    private static double ReadNumber(JsonElement element, string propertyName, double fallback)
    {
        return element.TryGetProperty(propertyName, out var value) &&
               value.ValueKind == JsonValueKind.Number &&
               value.TryGetDouble(out var number)
            ? number
            : fallback;
    }

    private static Control CreateIcon(JsonElement field)
    {
        var icon = field.TryGetProperty("icon", out var iconValue) ? iconValue.GetString() ?? string.Empty : string.Empty;
        var glyph = icon.ToLowerInvariant() switch
        {
            "check" or "success" => "✓",
            "close" or "cancel" => "×",
            "warning" => "⚠",
            "info" => "ⓘ",
            "play" => "▶",
            "pause" => "⏸",
            "stop" => "⏹",
            "heart" => "♥",
            "star" => "★",
            _ => icon.Length == 1 ? icon : "•"
        };
        return new TextBlock { Text = glyph, FontSize = 24, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false, Focusable = false, IsTabStop = false };
    }

    private static Control CreateCard(JsonElement field)
    {
        var label = field.TryGetProperty("label", out var labelValue) ? labelValue.GetString() ?? string.Empty : string.Empty;
        var padding = ReadNumber(field, "padding", 12);
        var background = field.TryGetProperty("background", out var backgroundValue) ? backgroundValue.GetString() ?? string.Empty : string.Empty;
        var cornerRadius = ReadNumber(field, "cornerRadius", 8);
        var content = new StackPanel { Spacing = 6 };
        if (label.Length > 0) content.Children.Add(new TextBlock { Text = label, FontWeight = FontWeight.SemiBold });
        return new Border
        {
            Padding = new Thickness(padding),
            Margin = new Thickness(2),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(cornerRadius),
            Background = string.IsNullOrWhiteSpace(background) ? null : Avalonia.Media.Brush.Parse(background),
            Child = content
        };
    }

    private static Control CreateScrollView(JsonElement field)
    {
        var label = field.TryGetProperty("label", out var labelValue) ? labelValue.GetString() ?? string.Empty : string.Empty;
        var padding = ReadNumber(field, "padding", 0);
        var content = new StackPanel { Spacing = 6 };
        if (padding > 0) content.Margin = new Thickness(padding);
        if (label.Length > 0) content.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap });
        return new ScrollViewer
        {
            MaxHeight = 320,
            Background = TryParseBrush(field.TryGetProperty("background", out var backgroundValue) ? backgroundValue.GetString() : null),
            Content = content
        };
    }

    private static IBrush? TryParseBrush(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return Avalonia.Media.Brush.Parse(value); }
        catch (FormatException) { return null; }
        catch (ArgumentException) { return null; }
    }

    private static Avalonia.Controls.NativeWebView CreateWebView(JsonElement field, string instanceId, string fieldName)
    {
        var view = new Avalonia.Controls.NativeWebView
        {
            MinHeight = 240,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        var source = field.TryGetProperty("webViewSource", out var sourceValue) ? sourceValue.GetString() ?? "about:blank" : "about:blank";
        var html = field.TryGetProperty("webViewHtml", out var htmlValue) ? htmlValue.GetString() ?? string.Empty : string.Empty;
        var userAgent = field.TryGetProperty("webViewUserAgent", out var userAgentValue) ? userAgentValue.GetString() ?? string.Empty : string.Empty;
        var background = field.TryGetProperty("webViewBackground", out var backgroundValue) ? backgroundValue.GetString() ?? string.Empty : string.Empty;
        if (!string.IsNullOrWhiteSpace(userAgent)) view.UserAgent = userAgent;
        if (!string.IsNullOrWhiteSpace(background)) view.Background = new SolidColorBrush(Color.Parse(background));
        if (instanceId.Length > 0 && fieldName.Length > 0) WebViews[WebViewKey(instanceId, fieldName)] = view;
        if (!string.IsNullOrEmpty(html)) view.AdapterCreated += (_, _) => view.NavigateToString(html);
        else view.Source = ResolveAndroidWebViewUri(source);
        return view;
    }

    public static string WebViewCommand(string instanceId, string fieldName, string command, string? argument)
    {
        if (!WebViews.TryGetValue(WebViewKey(instanceId, fieldName), out var view))
            throw new InvalidOperationException("UIForm WebView is not active.");

        string result = string.Empty;
        void Execute()
        {
            result = command.ToLowerInvariant() switch
            {
                "source" => view.Source?.ToString() ?? string.Empty,
                "navigate" => NavigateWebView(view, argument),
                "html" => NavigateWebViewHtml(view, argument),
                "script" => WaitWebView(view.InvokeScript(argument ?? string.Empty)) ?? string.Empty,
                "back" => BoolWebView(view.GoBack()),
                "forward" => BoolWebView(view.GoForward()),
                "refresh" => BoolWebView(view.Refresh()),
                "stop" => BoolWebView(view.Stop()),
                "cangoback" => BoolWebView(view.CanGoBack),
                "cangoforward" => BoolWebView(view.CanGoForward),
                "useragent:get" => view.UserAgent ?? string.Empty,
                "useragent:set" => SetWebViewUserAgent(view, argument),
                "background:get" => view.Background?.ToString() ?? string.Empty,
                "background:set" => SetWebViewBackground(view, argument),
                "adapterinfo" => view.AdapterInfo?.ToString() ?? string.Empty,
                "platformhandle" => view.TryGetPlatformHandle()?.Handle.ToString() ?? string.Empty,
                "copy" => EditWebView(view, manager => manager.Copy()),
                "cut" => EditWebView(view, manager => manager.Cut()),
                "paste" => EditWebView(view, manager => manager.Paste()),
                "selectall" => EditWebView(view, manager => manager.SelectAll()),
                "undo" => EditWebView(view, manager => manager.Undo()),
                "redo" => EditWebView(view, manager => manager.Redo()),
                "cookies:get" => GetWebViewCookies(view),
                "cookies:set" => SetWebViewCookie(view, argument),
                "cookies:delete" => DeleteWebViewCookie(view, argument),
                "cookies:clear" => ClearWebViewCookies(view),
                _ => throw new InvalidOperationException("Unknown UIForm WebView command: " + command)
            };
        }
        if (Dispatcher.UIThread.CheckAccess()) Execute(); else Dispatcher.UIThread.Invoke(Execute);
        return result;
    }

    private static void RemoveWebViews(string instanceId)
    {
        if (instanceId.Length == 0) return;
        var prefix = instanceId + "\u001f";
        foreach (var pair in WebViews)
            if (pair.Key.StartsWith(prefix, StringComparison.Ordinal))
                WebViews.TryRemove(pair.Key, out _);
    }

    private static string NavigateWebView(Avalonia.Controls.NativeWebView view, string? value)
    {
        var uri = ResolveAndroidWebViewUri(value);
        view.Navigate(uri);
        return uri.AbsoluteUri;
    }

    private static Uri ResolveAndroidWebViewUri(string? value)
    {
        var source = string.IsNullOrWhiteSpace(value) ? "about:blank" : value.Trim();
        if (Uri.TryCreate(source, UriKind.Absolute, out var absolute))
        {
            if (absolute.Scheme is "http" or "https" ||
                absolute.IsFile && absolute.AbsolutePath.StartsWith("/android_asset/", StringComparison.OrdinalIgnoreCase) ||
                absolute.Scheme.Equals("about", StringComparison.OrdinalIgnoreCase) && absolute.AbsoluteUri.Equals("about:blank", StringComparison.OrdinalIgnoreCase))
                return absolute;
            throw new InvalidOperationException("UIForm WebView source must use HTTP, HTTPS, an app-local file, or about:blank.");
        }
        if (Path.IsPathRooted(source) || source.Contains("..", StringComparison.Ordinal))
            throw new InvalidOperationException("UIForm WebView local source must be an app asset path without '..'.");
        if (!source.StartsWith("assets/", StringComparison.OrdinalIgnoreCase) && !source.StartsWith("assets\\", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("UIForm WebView local source must use the app assets/ directory.");
        return new Uri(ResolveAndroidImagePath(source));
    }

    private static string NavigateWebViewHtml(Avalonia.Controls.NativeWebView view, string? html) { view.NavigateToString(html ?? string.Empty); return "true"; }
    private static string SetWebViewUserAgent(Avalonia.Controls.NativeWebView view, string? value) { view.UserAgent = value ?? string.Empty; return view.UserAgent ?? string.Empty; }
    private static string SetWebViewBackground(Avalonia.Controls.NativeWebView view, string? value) { if (!string.IsNullOrWhiteSpace(value)) view.Background = new SolidColorBrush(Color.Parse(value)); return view.Background?.ToString() ?? string.Empty; }
    private static string EditWebView(Avalonia.Controls.NativeWebView view, Action<Avalonia.Controls.NativeWebViewCommandManager> action) { var manager = view.TryGetCommandManager(); if (manager is null) return "false"; action(manager); return "true"; }
    private static string GetWebViewCookies(Avalonia.Controls.NativeWebView view) { var manager = view.TryGetCookieManager(); if (manager is null) return "[]"; var cookies = WaitWebView(manager.GetCookiesAsync()) ?? []; return JsonSerializer.Serialize(cookies.Select(cookie => new { cookie.Name, cookie.Value, cookie.Domain, cookie.Path, cookie.Secure, cookie.HttpOnly })); }
    private static string SetWebViewCookie(Avalonia.Controls.NativeWebView view, string? payload) { var manager = view.TryGetCookieManager(); if (manager is null) return "false"; using var document = JsonDocument.Parse(payload ?? "{}"); manager.AddOrUpdateCookie(BuildWebViewCookie(document.RootElement, true)); return "true"; }
    private static string DeleteWebViewCookie(Avalonia.Controls.NativeWebView view, string? payload) { var manager = view.TryGetCookieManager(); if (manager is null) return "false"; using var document = JsonDocument.Parse(payload ?? "{}"); var cookie = BuildWebViewCookie(document.RootElement, false); manager.DeleteCookie(cookie.Name, cookie.Domain, cookie.Path); return "true"; }
    private static string ClearWebViewCookies(Avalonia.Controls.NativeWebView view) { var manager = view.TryGetCookieManager(); if (manager is null) return "false"; var cookies = WaitWebView(manager.GetCookiesAsync()) ?? []; foreach (var cookie in cookies) manager.DeleteCookie(cookie.Name, cookie.Domain, cookie.Path); return "true"; }
    private static System.Net.Cookie BuildWebViewCookie(JsonElement root, bool includeValue) { static string Read(JsonElement value, string name, string fallback = "") => value.TryGetProperty(name, out var property) ? property.GetString() ?? fallback : fallback; var name = Read(root, "name"); var domain = Read(root, "domain"); var path = Read(root, "path", "/"); if (name.Length == 0 || domain.Length == 0) throw new InvalidOperationException("WebView cookies require name and domain."); return new System.Net.Cookie(name, includeValue ? Read(root, "value") : string.Empty, path.Length == 0 ? "/" : path, domain); }
    private static T? WaitWebView<T>(Task<T> task) { if (!Dispatcher.UIThread.CheckAccess() || task.IsCompleted) return task.GetAwaiter().GetResult(); var frame = new DispatcherFrame(); task.ContinueWith(_ => Dispatcher.UIThread.Post(() => frame.Continue = false), TaskScheduler.Default); Dispatcher.UIThread.PushFrame(frame); return task.GetAwaiter().GetResult(); }
    private static string BoolWebView(bool value) => value ? "true" : "false";
    private static string WebViewKey(string instanceId, string fieldName) => instanceId + "\u001f" + fieldName.ToLowerInvariant();

    private const int MaximumAndroidImageBytes = 32 * 1024 * 1024;

    private static HttpClient CreateAndroidImageHttpClient(string certificateValidation)
    {
        var mode = string.IsNullOrWhiteSpace(certificateValidation) ? "Strict" : certificateValidation.Trim();
        if (!(mode.Equals("Strict", StringComparison.OrdinalIgnoreCase) ||
              mode.Equals("AllowSelfSigned", StringComparison.OrdinalIgnoreCase) ||
              mode.Equals("Insecure", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Image certificate validation must be Strict, AllowSelfSigned, or Insecure.");

        var handler = new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip |
                                     System.Net.DecompressionMethods.Deflate |
                                     System.Net.DecompressionMethods.Brotli,
            ServerCertificateCustomValidationCallback = (_, _, chain, errors) =>
            {
                if (errors == System.Net.Security.SslPolicyErrors.None) return true;
                if (mode.Equals("Insecure", StringComparison.OrdinalIgnoreCase)) return true;
                if (!mode.Equals("AllowSelfSigned", StringComparison.OrdinalIgnoreCase)) return false;
                if ((errors & (System.Net.Security.SslPolicyErrors.RemoteCertificateNameMismatch |
                               System.Net.Security.SslPolicyErrors.RemoteCertificateNotAvailable)) != 0)
                    return false;
                var statuses = chain?.ChainStatus ?? [];
                return statuses.Length > 0 && statuses.All(status =>
                    status.Status is System.Security.Cryptography.X509Certificates.X509ChainStatusFlags.UntrustedRoot or
                                     System.Security.Cryptography.X509Certificates.X509ChainStatusFlags.PartialChain or
                                     System.Security.Cryptography.X509Certificates.X509ChainStatusFlags.NoError);
            }
        };
        return new HttpClient(handler, disposeHandler: true) { Timeout = TimeSpan.FromSeconds(15) };
    }

    private static Control CreateButtonContent(string icon, string imageSource, string label)
    {
        var content = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6 };
        if (!string.IsNullOrWhiteSpace(icon)) content.Children.Add(new TextBlock { Text = icon, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
        if (!string.IsNullOrWhiteSpace(imageSource))
        {
            var image = new Avalonia.Controls.Image { Width = 20, Height = 20, Stretch = Stretch.Uniform };
            var container = new Border { Child = image, Width = 20, Height = 20 };
            content.Children.Add(container);
            _ = LoadAndroidImageAsync(container, image, imageSource, "Strict", label);
        }
        content.Children.Add(new TextBlock { Text = label, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
        return content;
    }

    private static Control CreateCameraPreview()
    {
        var activity = MainActivity.Current;
        if (activity is null || ContextCompat.CheckSelfPermission(activity, global::Android.Manifest.Permission.Camera) != global::Android.Content.PM.Permission.Granted)
        {
            activity?.RequestCameraPermission();
            return new TextBlock { Text = "Camera permission is required. Grant permission and reopen the form.", TextWrapping = TextWrapping.Wrap };
        }
        return new GeneratedAndroidCameraPreviewControl { MinHeight = 180 };
    }

    private static Control CreateUnsupportedComponent(string message)
    {
        var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8) };
        AutomationProperties.SetName(text, message);
        AutomationProperties.SetHelpText(text, "Unsupported UIForm component");
        return text;
    }

    private static TextBox CreateSpecialTextField(string placeholder, double cornerRadius, Avalonia.Input.TextInput.TextInputContentType contentType)
    {
        var editor = new TextBox { PlaceholderText = placeholder, CornerRadius = new CornerRadius(cornerRadius) };
        Avalonia.Input.TextInput.TextInputOptions.SetContentType(editor, contentType);
        return editor;
    }

    private static Control CreateCarousel(JsonElement field)
    {
        var sources = field.TryGetProperty("carouselSources", out var sourceValues) && sourceValues.ValueKind == JsonValueKind.Array
            ? sourceValues.EnumerateArray().Select(source => source.GetString() ?? string.Empty).Where(source => source.Length > 0).ToArray()
            : Array.Empty<string>();
        var index = field.TryGetProperty("carouselIndex", out var indexValue) && indexValue.TryGetInt32(out var selectedIndex) ? selectedIndex : 0;
        var loop = field.TryGetProperty("carouselLoop", out var loopValue) && loopValue.ValueKind == JsonValueKind.True;
        var autoAdvance = field.TryGetProperty("carouselAutoAdvance", out var autoAdvanceValue) && autoAdvanceValue.TryGetInt32(out var interval) ? interval : (int?)null;
        return new GeneratedAndroidCarouselControl
        {
            MinHeight = 220,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            LoadImage = source =>
            {
                var imageField = JsonSerializer.SerializeToElement(new { imageSource = source });
                return CreateImage(imageField);
            },
            Loop = loop,
            AutoAdvanceMilliseconds = autoAdvance,
            Sources = sources,
            CurrentIndex = index
        };
    }

    private static Control CreateImage(JsonElement field)
    {
        var image = new Avalonia.Controls.Image { MaxHeight = 320, Stretch = Stretch.Uniform };
        var source = field.TryGetProperty("imageSource", out var sourceValue) ? sourceValue.GetString() ?? string.Empty : string.Empty;
        var altText = field.TryGetProperty("imageAltText", out var altValue) ? altValue.GetString() ?? string.Empty : string.Empty;
        var certificateValidation = field.TryGetProperty("imageCertificateValidation", out var certificateValue) ? certificateValue.GetString() ?? "Strict" : "Strict";
        var container = new Border
        {
            Child = image,
            MinHeight = 48,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        if (!string.IsNullOrWhiteSpace(altText)) AutomationProperties.SetName(image, altText);
        _ = LoadAndroidImageAsync(container, image, source, certificateValidation, altText);
        return container;
    }

    private static async Task LoadAndroidImageAsync(Border container, Avalonia.Controls.Image image, string source, string certificateValidation, string altText)
    {
        CancellationTokenSource? activeLoad = null;
        var started = 0;
        async Task LoadAsync(CancellationTokenSource cancellation)
        {
            var cancellationToken = cancellation.Token;
            try
            {
                var bytes = await ReadAndroidImageBytesAsync(source, certificateValidation, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                using var stream = new MemoryStream(bytes, writable: false);
                var bitmap = new Bitmap(stream);
                try
                {
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        image.Source = bitmap;
                        container.Child = image;
                    });
                }
                catch
                {
                    bitmap.Dispose();
                    throw;
                }
            }
            catch (System.OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                if (cancellationToken.IsCancellationRequested) return;
                Log.Error("XPScript", "UIForm image failed: " + exception.Message);
                var failureText = string.IsNullOrWhiteSpace(altText) ? "Image unavailable." : altText + " (image unavailable)";
                try
                {
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        AutomationProperties.SetName(container, failureText);
                        container.Child = new TextBlock { Text = failureText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8) };
                        container.MinHeight = 96;
                        container.BorderThickness = new Thickness(1);
                        container.BorderBrush = Brushes.Gray;
                    });
                }
                catch (System.OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                }
            }
            finally
            {
                Interlocked.CompareExchange(ref activeLoad, null, cancellation);
                cancellation.Dispose();
            }
        }

        void StartLoad()
        {
            if (Interlocked.Exchange(ref started, 1) != 0) return;
            var cancellation = new CancellationTokenSource();
            var previous = Interlocked.Exchange(ref activeLoad, cancellation);
            previous?.Cancel();
            _ = LoadAsync(cancellation);
        }

        container.AttachedToVisualTree += (_, _) => StartLoad();
        container.DetachedFromVisualTree += (_, _) =>
        {
            Interlocked.Exchange(ref started, 0);
            var cancellation = Interlocked.Exchange(ref activeLoad, null);
            cancellation?.Cancel();
            if (image.Source is IDisposable disposableImage)
            {
                image.Source = null;
                disposableImage.Dispose();
            }
        };
        if (container.IsAttachedToVisualTree()) StartLoad();
    }

    private static async Task<byte[]> ReadAndroidImageBytesAsync(string source, string certificateValidation, CancellationToken cancellationToken = default)
    {
        var value = (source ?? string.Empty).Trim();
        if (value.Length == 0) throw new InvalidOperationException("UIForm image source is empty.");
        if (value.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            var comma = value.IndexOf(',');
            if (comma <= 0 || !value[..comma].Contains(";base64", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("UIForm Android Image supports base64 data:image URLs.");
            var encoded = value[(comma + 1)..];
            var padding = encoded.EndsWith("==", StringComparison.Ordinal) ? 2 : encoded.EndsWith("=", StringComparison.Ordinal) ? 1 : 0;
            if (encoded.Length > ((MaximumAndroidImageBytes + 2L) / 3L) * 4L || encoded.Length / 4L * 3L - padding > MaximumAndroidImageBytes)
                throw new InvalidOperationException("UIForm image exceeds the 32 MiB limit.");
            var bytes = Convert.FromBase64String(encoded);
            ValidateAndroidImageSize(bytes.LongLength);
            return bytes;
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            using var http = CreateAndroidImageHttpClient(certificateValidation);
            using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is long contentLength && contentLength > MaximumAndroidImageBytes)
                throw new InvalidOperationException("UIForm image exceeds the 32 MiB limit.");
            await using var remoteStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            return await ReadAndroidImageStreamAsync(remoteStream, cancellationToken).ConfigureAwait(false);
        }

        var path = ResolveAndroidImagePath(value);
        await using var localStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return await ReadAndroidImageStreamAsync(localStream, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<byte[]> ReadAndroidImageStreamAsync(Stream source, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        while (true)
        {
            var count = await source.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (count == 0) break;
            if (buffer.Length + count > MaximumAndroidImageBytes)
                throw new InvalidOperationException("UIForm image exceeds the 32 MiB limit.");
            await buffer.WriteAsync(chunk.AsMemory(0, count)).ConfigureAwait(false);
        }
        ValidateAndroidImageSize(buffer.Length);
        return buffer.ToArray();
    }

    private static string ResolveAndroidImagePath(string source)
    {
        var value = (source ?? string.Empty).Trim();
        if (Path.IsPathRooted(value))
        {
            var rootedPath = Path.GetFullPath(value);
            EnsureAndroidImagePathHasNoReparsePoints(rootedPath);
            return rootedPath;
        }
        if (value.Contains("..", StringComparison.Ordinal))
            throw new InvalidOperationException("UIForm image relative path may not contain '..'.");

        var normalized = value.Replace('/', Path.DirectorySeparatorChar);
        var baseDirectory = Path.GetFullPath(AppContext.BaseDirectory);
        var assetsPrefix = "assets" + Path.DirectorySeparatorChar;
        if (normalized.StartsWith(assetsPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var assetRelative = normalized[assetsPrefix.Length..];
            var roots = new[]
            {
                Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "assets"),
                Path.Combine(baseDirectory, "assets")
            };
            foreach (var rootPath in roots)
            {
                var root = Path.GetFullPath(rootPath);
                var assetCandidate = Path.GetFullPath(Path.Combine(root, assetRelative));
                if (!assetCandidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("UIForm packaged image path must remain inside an application assets directory.");
                EnsureAndroidPackagedAssetPath(assetCandidate, root);
                if (File.Exists(assetCandidate)) return assetCandidate;
            }
            return Path.GetFullPath(Path.Combine(roots[0], assetRelative));
        }

        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(baseDirectory, normalized)),
            Path.GetFullPath(Path.Combine(System.Environment.CurrentDirectory, normalized))
        };
        var candidate = candidates.FirstOrDefault(File.Exists) ?? candidates[0];
        EnsureAndroidImagePathHasNoReparsePoints(candidate);
        return candidate;
    }

    private static void EnsureAndroidImagePathHasNoReparsePoints(string candidate)
    {
        var fullPath = Path.GetFullPath(candidate);
        var root = Path.GetPathRoot(fullPath) ?? throw new InvalidOperationException("UIForm image path has no filesystem root.");
        var current = root;
        foreach (var segment in Path.GetRelativePath(root, fullPath).Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            if (!Directory.Exists(current) && !File.Exists(current)) continue;
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("UIForm image paths may not resolve through symbolic links or reparse points.");
        }
    }

    private static void EnsureAndroidPackagedAssetPath(string candidate, string root)
    {
        if (Directory.Exists(root) && (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("UIForm packaged image assets may not resolve through symbolic links or reparse points.");
        var current = root;
        foreach (var segment in Path.GetRelativePath(root, candidate).Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            if (!Directory.Exists(current) && !File.Exists(current)) continue;
            var attributes = File.GetAttributes(current);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("UIForm packaged image assets may not resolve through symbolic links or reparse points.");
        }
    }

    private static void ValidateAndroidImageSize(long length)
    {
        if (length <= 0 || length > MaximumAndroidImageBytes)
            throw new InvalidOperationException("UIForm image must contain between 1 byte and 32 MiB.");
    }

    private sealed class AndroidTemporalBounds
    {
        public bool IsApplying { get; set; }
        public DateTime? DateMinimum { get; init; }
        public DateTime? DateMaximum { get; init; }
        public TimeSpan? TimeMinimum { get; init; }
        public TimeSpan? TimeMaximum { get; init; }
        public DateTime? DateTimeMinimum { get; init; }
        public DateTime? DateTimeMaximum { get; init; }
        public DateTime? MonthMinimum { get; init; }
        public DateTime? MonthMaximum { get; init; }
    }

    private sealed class AndroidDateTimeFieldEditor : StackPanel
    {
        public Avalonia.Controls.CalendarDatePicker DateEditor { get; } = new Avalonia.Controls.CalendarDatePicker();
        public Avalonia.Controls.TimePicker TimeEditor { get; }

        public AndroidDateTimeFieldEditor(bool useSeconds)
        {
            TimeEditor = new Avalonia.Controls.TimePicker { UseSeconds = useSeconds };
            Spacing = 8;
            Orientation = Avalonia.Layout.Orientation.Horizontal;
            Children.Add(DateEditor);
            Children.Add(TimeEditor);
        }
    }

    private static bool HasTemporalSecondPrecision(JsonElement field, params string[] propertyNames)
    {
        foreach (var propertyName in propertyNames)
        {
            if (!field.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.String) continue;
            var text = value.GetString() ?? string.Empty;
            var timeText = text.Contains('T', StringComparison.Ordinal) ? text[(text.IndexOf('T') + 1)..] : text;
            if (TimeSpan.TryParse(timeText, System.Globalization.CultureInfo.InvariantCulture, out var time) && text.Contains(':', StringComparison.Ordinal) && time.Seconds != 0)
                return true;
        }
        return false;
    }

    private static void SetTemporalBounds(Control editor, JsonElement field)
    {
        if (editor is not (Avalonia.Controls.CalendarDatePicker or Avalonia.Controls.TimePicker or AndroidDateTimeFieldEditor or AndroidMonthFieldEditor)) return;
        static DateTime? ReadDate(JsonElement element, string propertyName, string format)
            => element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String &&
               DateTime.TryParseExact(value.GetString(), format, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date)
                ? date : null;
        static TimeSpan? ReadTime(JsonElement element, string propertyName)
            => element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String &&
               TimeSpan.TryParseExact(value.GetString(), new[] { "hh\\:mm", "hh\\:mm\\:ss" }, System.Globalization.CultureInfo.InvariantCulture, out var time)
                ? time : null;
        var bounds = new AndroidTemporalBounds
        {
            DateMinimum = ReadDate(field, "dateMinimum", "yyyy-MM-dd"),
            DateMaximum = ReadDate(field, "dateMaximum", "yyyy-MM-dd"),
            TimeMinimum = ReadTime(field, "timeMinimum"),
            TimeMaximum = ReadTime(field, "timeMaximum"),
            DateTimeMinimum = ReadDate(field, "dateTimeMinimum", "yyyy-MM-dd'T'HH:mm:ss"),
            DateTimeMaximum = ReadDate(field, "dateTimeMaximum", "yyyy-MM-dd'T'HH:mm:ss"),
            MonthMinimum = ReadDate(field, "monthMinimum", "yyyy-MM"),
            MonthMaximum = ReadDate(field, "monthMaximum", "yyyy-MM")
        };
        editor.Tag = bounds;
        if (editor is Avalonia.Controls.CalendarDatePicker datePicker)
        {
            datePicker.DisplayDateStart = bounds.DateMinimum?.Date;
            datePicker.DisplayDateEnd = bounds.DateMaximum?.Date;
        }
        else if (editor is AndroidDateTimeFieldEditor dateTimeEditor)
        {
            dateTimeEditor.DateEditor.DisplayDateStart = bounds.DateTimeMinimum?.Date;
            dateTimeEditor.DateEditor.DisplayDateEnd = bounds.DateTimeMaximum?.Date;
            if (bounds.DateTimeMinimum is { } minimum && dateTimeEditor.DateEditor.SelectedDate?.Date == minimum.Date && minimum.TimeOfDay.Seconds != 0)
                dateTimeEditor.TimeEditor.UseSeconds = true;
            if (bounds.DateTimeMaximum is { } maximum && dateTimeEditor.DateEditor.SelectedDate?.Date == maximum.Date && maximum.TimeOfDay.Seconds != 0)
                dateTimeEditor.TimeEditor.UseSeconds = true;
        }
        else if (editor is AndroidMonthFieldEditor monthEditor)
        {
            var wasApplying = bounds.IsApplying;
            bounds.IsApplying = true;
            try
            {
            var currentYear = Convert.ToInt32(monthEditor.YearEditor.Value ?? DateTime.Now.Year, System.Globalization.CultureInfo.InvariantCulture);
            var minimumYear = bounds.MonthMinimum?.Year ?? 1;
            var maximumYear = bounds.MonthMaximum?.Year ?? 9999;
            monthEditor.YearEditor.Minimum = minimumYear;
            monthEditor.YearEditor.Maximum = maximumYear;
            if (currentYear < minimumYear) monthEditor.YearEditor.Value = minimumYear;
            else if (currentYear > maximumYear) monthEditor.YearEditor.Value = maximumYear;
            var minimumMonth = currentYear == minimumYear ? bounds.MonthMinimum?.Month ?? 1 : 1;
            var maximumMonth = currentYear == maximumYear ? bounds.MonthMaximum?.Month ?? 12 : 12;
            if (minimumMonth > maximumMonth) minimumMonth = maximumMonth;
            monthEditor.MonthEditor.ItemsSource = Enumerable.Range(minimumMonth, maximumMonth - minimumMonth + 1)
                .Select(month => month.ToString("00", System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            if (monthEditor.MonthEditor.SelectedIndex < 0 || monthEditor.MonthEditor.SelectedIndex >= monthEditor.MonthEditor.ItemCount)
                monthEditor.MonthEditor.SelectedIndex = 0;
            }
            finally { bounds.IsApplying = wasApplying; }
        }
        else if (editor is Avalonia.Controls.TimePicker timePicker)
        {
            if (bounds.TimeMinimum is { } minimum && minimum.Seconds != 0 || bounds.TimeMaximum is { } maximum && maximum.Seconds != 0)
                timePicker.UseSeconds = true;
        }
    }

    private static bool ClampTemporalEditorToBounds(Control editor)
    {
        if (editor.Tag is not AndroidTemporalBounds bounds) return false;
        if (bounds.IsApplying) return true;
        var current = GetTemporalEditorValue(editor);
        if (string.IsNullOrEmpty(current)) return false;
        string? clamped = null;
        if (editor is Avalonia.Controls.TimePicker && TimeSpan.TryParse(current, System.Globalization.CultureInfo.InvariantCulture, out var time))
        {
            var value = time;
            if (bounds.TimeMinimum is { } minimum && value < minimum) value = minimum;
            if (bounds.TimeMaximum is { } maximum && value > maximum) value = maximum;
            if (value != time) clamped = value.ToString(@"hh\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture);
        }
        if (clamped is null) return false;
        bounds.IsApplying = true;
        try { SetTemporalEditorValue(editor, clamped); }
        finally { bounds.IsApplying = false; }
        return true;
    }

    private sealed class AndroidMonthFieldEditor : StackPanel
    {
        public NumericUpDown YearEditor { get; } = new NumericUpDown { Minimum = 1, Maximum = 9999, Width = 120 };
        public ComboBox MonthEditor { get; } = new ComboBox
        {
            ItemsSource = Enumerable.Range(1, 12).Select(month => month.ToString("00", System.Globalization.CultureInfo.InvariantCulture)).ToArray(),
            Width = 100
        };

        public AndroidMonthFieldEditor()
        {
            Spacing = 8;
            Orientation = Avalonia.Layout.Orientation.Horizontal;
            Children.Add(YearEditor);
            Children.Add(MonthEditor);
        }
    }

    private sealed class AndroidWeekFieldEditor : StackPanel
    {
        public NumericUpDown YearEditor { get; } = new NumericUpDown { Minimum = 1, Maximum = 9999, Width = 120 };
        public NumericUpDown WeekEditor { get; } = new NumericUpDown { Minimum = 1, Maximum = 53, Width = 100 };

        public AndroidWeekFieldEditor()
        {
            Spacing = 8;
            Orientation = Avalonia.Layout.Orientation.Horizontal;
            Children.Add(YearEditor);
            Children.Add(WeekEditor);
        }
    }

    private sealed class AndroidColorFieldEditor : StackPanel
    {
        public TextBox ValueEditor { get; } = new TextBox { PlaceholderText = "#RRGGBB", MinWidth = 180 };
        public Border Preview { get; } = new Border { Width = 36, Height = 36, BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray };

        public AndroidColorFieldEditor()
        {
            Spacing = 8;
            Orientation = Avalonia.Layout.Orientation.Horizontal;
            ValueEditor.TextChanged += (_, _) =>
            {
                if (Avalonia.Media.Color.TryParse(ValueEditor.Text, out var color))
                    Preview.Background = new Avalonia.Media.SolidColorBrush(color);
            };
            Preview.Tapped += (_, _) => ShowColorMap();
            Children.Add(ValueEditor);
            Children.Add(Preview);
        }

        private void ShowColorMap()
        {
            var grid = new UniformGrid { Rows = 8, Columns = 18, Margin = new Thickness(6) };
            for (var y = 0; y < 8; y++)
            for (var x = 0; x < 18; x++)
            {
                var color = ColorMapColorAt(18, 8, x, y);
                var button = new Avalonia.Controls.Button { Width = 24, Height = 24, Padding = new Thickness(0), Background = new SolidColorBrush(Color.Parse(color)) };
                button.Click += (_, _) => ValueEditor.Text = color;
                grid.Children.Add(button);
            }
            var flyout = new Flyout { Content = grid, Placement = PlacementMode.Bottom };
            flyout.ShowAt(Preview);
        }

        private static string ColorMapColorAt(int width, int height, int x, int y)
        {
            var hue = width <= 1 ? 0d : (double)x / (width - 1) * 360d;
            var saturation = height <= 1 ? 1d : (double)y / (height - 1);
            var chroma = saturation;
            var segment = hue / 60d;
            var intermediate = chroma * (1d - Math.Abs(segment % 2d - 1d));
            var (red, green, blue) = segment switch
            {
                < 1d => (chroma, intermediate, 0d), < 2d => (intermediate, chroma, 0d),
                < 3d => (0d, chroma, intermediate), < 4d => (0d, intermediate, chroma),
                < 5d => (intermediate, 0d, chroma), _ => (chroma, 0d, intermediate)
            };
            return $"#{(int)Math.Round(red * 255d):X2}{(int)Math.Round(green * 255d):X2}{(int)Math.Round(blue * 255d):X2}";
        }
    }

    private static bool SetTemporalEditorValue(Control editor, string text)
    {
        if (editor is Avalonia.Controls.CalendarDatePicker datePicker)
        {
            if (DateTime.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AllowWhiteSpaces, out var date))
                datePicker.SelectedDate = date;
            else
                datePicker.SelectedDate = null;
            return true;
        }
        if (editor is Avalonia.Controls.TimePicker timePicker)
        {
            timePicker.SelectedTime = TimeSpan.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var time) ? time : null;
            return true;
        }
        if (editor is AndroidDateTimeFieldEditor dateTimeEditor)
        {
            if (DateTime.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AllowWhiteSpaces, out var dateTime))
            {
                dateTimeEditor.DateEditor.SelectedDate = dateTime;
                dateTimeEditor.TimeEditor.SelectedTime = dateTime.TimeOfDay;
            }
            else
            {
                dateTimeEditor.DateEditor.SelectedDate = null;
                dateTimeEditor.TimeEditor.SelectedTime = null;
            }
            return true;
        }
        if (editor is AndroidMonthFieldEditor monthEditor)
        {
            if (DateTime.TryParseExact(text + "-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var month))
            {
                monthEditor.YearEditor.Value = month.Year;
                monthEditor.MonthEditor.SelectedIndex = month.Month - 1;
            }
            else
            {
                monthEditor.YearEditor.Value = DateTime.Now.Year;
                monthEditor.MonthEditor.SelectedIndex = DateTime.Now.Month - 1;
            }
            return true;
        }
        if (editor is AndroidWeekFieldEditor weekEditor)
        {
            var weekParts = text.Split('-');
            if (weekParts.Length == 2 && int.TryParse(weekParts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var weekYear) &&
                weekParts[1].StartsWith("W", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(weekParts[1][1..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var weekNumber) &&
                weekNumber is >= 1 and <= 53)
            {
                weekEditor.YearEditor.Value = weekYear;
                weekEditor.WeekEditor.Value = weekNumber;
            }
            else
            {
                var now = DateTime.Now;
                weekEditor.YearEditor.Value = System.Globalization.ISOWeek.GetYear(now);
                weekEditor.WeekEditor.Value = System.Globalization.ISOWeek.GetWeekOfYear(now);
            }
            return true;
        }
        if (editor is AndroidColorFieldEditor colorEditor)
        {
            colorEditor.ValueEditor.Text = text;
            return true;
        }
        return false;
    }

    private static string? GetTemporalEditorValue(Control editor)
    {
        if (editor is Avalonia.Controls.CalendarDatePicker datePicker)
            return datePicker.SelectedDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        if (editor is Avalonia.Controls.TimePicker timePicker)
        {
            var time = timePicker.SelectedTime;
            return time is null ? string.Empty : timePicker.UseSeconds
                ? time.Value.ToString(@"hh\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture)
                : time.Value.ToString(@"hh\:mm", System.Globalization.CultureInfo.InvariantCulture);
        }
        if (editor is AndroidDateTimeFieldEditor dateTimeEditor)
        {
            if (dateTimeEditor.DateEditor.SelectedDate is not DateTime date) return string.Empty;
            var time = dateTimeEditor.TimeEditor.SelectedTime ?? TimeSpan.Zero;
            return date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + "T" +
                   (dateTimeEditor.TimeEditor.UseSeconds
                       ? time.ToString(@"hh\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture)
                       : time.ToString(@"hh\:mm", System.Globalization.CultureInfo.InvariantCulture));
        }
        if (editor is AndroidMonthFieldEditor monthEditor)
        {
            var year = Convert.ToInt32(monthEditor.YearEditor.Value ?? DateTime.Now.Year, System.Globalization.CultureInfo.InvariantCulture);
            var month = monthEditor.MonthEditor.SelectedIndex >= 0 ? monthEditor.MonthEditor.SelectedIndex + 1 : DateTime.Now.Month;
            return year.ToString("0000", System.Globalization.CultureInfo.InvariantCulture) + "-" +
                   month.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }
        if (editor is AndroidWeekFieldEditor weekEditor)
        {
            var year = Convert.ToInt32(weekEditor.YearEditor.Value ?? System.Globalization.ISOWeek.GetYear(DateTime.Now), System.Globalization.CultureInfo.InvariantCulture);
            var week = Convert.ToInt32(weekEditor.WeekEditor.Value ?? System.Globalization.ISOWeek.GetWeekOfYear(DateTime.Now), System.Globalization.CultureInfo.InvariantCulture);
            return year.ToString("0000", System.Globalization.CultureInfo.InvariantCulture) + "-W" + week.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }
        if (editor is AndroidColorFieldEditor colorEditor)
            return colorEditor.ValueEditor.Text ?? string.Empty;
        return null;
    }

    private static void SetEditorValue(Control editor, JsonElement value)
    {
        var text = value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.ToString();
        if (SetTemporalEditorValue(editor, text)) return;
        if (editor is TextBox textBox) textBox.Text = text;
        else if (editor is NumericUpDown numericEditor && decimal.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var numericValue))
            numericEditor.Value = Math.Clamp(numericValue, numericEditor.Minimum, numericEditor.Maximum);
        else if (editor is Avalonia.Controls.CheckBox checkBox)
            checkBox.IsChecked = value.ValueKind == JsonValueKind.True || text.Equals("true", StringComparison.OrdinalIgnoreCase);
        else if (editor is Avalonia.Controls.ToggleSwitch toggleSwitch)
            toggleSwitch.IsChecked = value.ValueKind == JsonValueKind.True || text.Equals("true", StringComparison.OrdinalIgnoreCase);
        else if (editor is ComboBox comboBox)
        {
            if (comboBox.ItemsSource is IEnumerable<ChoiceItem> choices)
            {
                var choice = choices.FirstOrDefault(option => option.Value.Equals(text, StringComparison.Ordinal));
                comboBox.SelectedItem = choice;
                comboBox.Text = choice?.Text ?? text;
            }
            else if (comboBox.IsEditable) comboBox.Text = text;
            else comboBox.SelectedItem = text;
        }
        else if (editor is ListBox listBox)
        {
            if (value.ValueKind == JsonValueKind.Array)
            {
                SetEditorValues(editor, value);
            }
            else if (listBox.ItemsSource is IEnumerable<ChoiceItem> choices)
                listBox.SelectedItem = choices.FirstOrDefault(option => option.Value.Equals(text, StringComparison.Ordinal));
            else listBox.SelectedItem = text;
        }
        else if (editor is Slider slider && double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number))
            slider.Value = number;
        else if (editor is StackPanel radioPanel && radioPanel.Tag?.ToString() != "checkboxes")
        {
            foreach (var radio in radioPanel.Children.OfType<Avalonia.Controls.RadioButton>())
                radio.IsChecked = string.Equals(Convert.ToString(radio.Tag, System.Globalization.CultureInfo.InvariantCulture), text, StringComparison.Ordinal);
        }
        else if (editor is StackPanel checkBoxPanel)
        {
            foreach (var groupCheckBox in checkBoxPanel.Children.OfType<Avalonia.Controls.CheckBox>())
                groupCheckBox.IsChecked = value.ValueKind == JsonValueKind.Array
                    ? value.EnumerateArray().Any(item => string.Equals(item.ToString(), groupCheckBox.Tag?.ToString(), StringComparison.Ordinal))
                    : string.Equals(groupCheckBox.Tag?.ToString(), text, StringComparison.Ordinal);
        }
    }

    private static object? GetEditorValue(Control editor)
    {
        if (editor is Avalonia.Controls.CalendarDatePicker or Avalonia.Controls.TimePicker or AndroidDateTimeFieldEditor or AndroidMonthFieldEditor or AndroidWeekFieldEditor or AndroidColorFieldEditor)
            return GetTemporalEditorValue(editor);

                if (editor is Avalonia.Controls.Button fileButton)
                    return fileButton.Tag is JsonElement fileValue ? fileValue : fileButton.Tag?.ToString() ?? string.Empty;

        return editor switch
        {
        TextBox textBox => textBox.Text ?? string.Empty,
        NumericUpDown numericEditor => numericEditor.Value,
        Avalonia.Controls.CheckBox checkBox => checkBox.IsChecked == true,
        Avalonia.Controls.ToggleSwitch toggleSwitch => toggleSwitch.IsChecked == true,
        ComboBox comboBox => comboBox.IsEditable && comboBox.SelectedItem is not ChoiceItem
            ? comboBox.Text ?? string.Empty
            : comboBox.SelectedItem is ChoiceItem selectedChoice ? selectedChoice.Value : comboBox.SelectedItem?.ToString() ?? string.Empty,
        ListBox listBox when listBox.SelectionMode.HasFlag(SelectionMode.Multiple) => listBox.SelectedItems?.Cast<object>().Select(item => item is ChoiceItem choice ? choice.Value : item?.ToString() ?? string.Empty).ToArray() ?? Array.Empty<string>(),
        ListBox listBox => listBox.SelectedItem is ChoiceItem selectedChoice ? selectedChoice.Value : listBox.SelectedItem?.ToString() ?? string.Empty,
        Slider slider => slider.Value,
        StackPanel radioPanel when radioPanel.Tag?.ToString() == "checkboxes" => radioPanel.Children.OfType<Avalonia.Controls.CheckBox>().Where(checkBox => checkBox.IsChecked == true).Select(checkBox => checkBox.Tag?.ToString() ?? string.Empty).ToArray(),
        StackPanel radioPanel => radioPanel.Children.OfType<Avalonia.Controls.RadioButton>().FirstOrDefault(radio => radio.IsChecked == true)?.Tag?.ToString() ?? string.Empty,
        _ => null
        };
    }
}
""";
}


