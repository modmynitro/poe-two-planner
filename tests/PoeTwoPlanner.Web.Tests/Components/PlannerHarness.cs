using System.Net;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using PoeTwoPlanner.Web.Services;

namespace PoeTwoPlanner.Web.Tests.Components;

/// <summary>
/// A bUnit context set up like the running app: TreeService reads the real tree data through a fake HTTP handler,
/// and the treeView.js module and its view object are mocked so their calls can be checked.
/// </summary>
public sealed class PlannerHarness : BunitContext
{
    public const string DraftKey = "poe2planner.draft";
    public const string CharacterKey = "poe2planner.character";

    /// <param name="scriptLoads">False makes importing treeView.js fail, as when the file can't be fetched.</param>
    public PlannerHarness(FixtureFiles? files = null, bool scriptLoads = true)
    {
        Files = files ?? new FixtureFiles();
        // The tree fixture takes a while to parse on a slow CI runner; bUnit's default wait is only one second.
        DefaultWaitTimeout = TimeSpan.FromSeconds(30);
        JSInterop.Mode = JSRuntimeMode.Loose;
        if (scriptLoads)
        {
            Module = JSInterop.SetupModule("./js/treeView.js");
        }
        else
        {
            var failingImport = new FailingImport();
            failingImport.SetException(JsError("Failed to fetch dynamically imported module"));
            JSInterop.AddInvocationHandler(failingImport);
            Module = new BunitJSModuleInterop(JSInterop); // never handed out; keeps the properties non-null
        }
        Module.Mode = JSRuntimeMode.Loose;
        _characterLoad = Module.Setup<string?>("loadDraft", CharacterKey);
        _characterLoad.SetResult(null);
        View = Module.SetupModule(i => i.Identifier == "init");
        View.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(new TreeService(
            new HttpClient(Files) { BaseAddress = new Uri("http://localhost/") }, NullLogger<TreeService>.Instance));
    }

    public FixtureFiles Files { get; }

    /// <summary>The mocked treeView.js module (drafts, download, clipboard, isNarrow).</summary>
    public BunitJSModuleInterop Module { get; }

    /// <summary>The pan/zoom object that the module's init returns (fit, zoom, focus).</summary>
    public BunitJSModuleInterop View { get; }

    /// <summary>
    /// Renders the planner and waits until its start-up is done: tree loaded, script imported, draft and character
    /// restored. The tree loads on another thread, so the page shows before that work has run. Every mocked call
    /// already has its answer, so once start-up asks for the stored character (its last call) the rest runs in the
    /// same piece of renderer work; a no-op queued behind it returns only after that.
    /// </summary>
    public IRenderedComponent<Pages.Planner> RenderPlanner()
    {
        var cut = Render<Pages.Planner>();
        // Polled: WaitForState only re-checks after a render, and this call comes after the last one.
        var asked = SpinWait.SpinUntil(
            () => Module.Invocations["loadDraft"].Any(i => (string?)i.Arguments[0] == CharacterKey), TimeSpan.FromSeconds(30));
        Assert.True(asked, "The planner did not finish starting up.");
        cut.InvokeAsync(() => { }).Wait();
        Assert.Single(cut.FindAll(".planner"));
        return cut;
    }

    public void Draft(string? json) => Module.Setup<string?>("loadDraft", DraftKey).SetResult(json);

    public void StoredCharacter(string? text) => _characterLoad.SetResult(text);

    private readonly JSRuntimeInvocationHandler<string?> _characterLoad;

    public void Narrow(bool narrow) => Module.Setup<bool>("isNarrow").SetResult(narrow);

    public void Confirm(bool answer) => JSInterop.Setup<bool>("confirm", _ => true).SetResult(answer);

    /// <summary>The last text saved under the key, or null if nothing was saved.</summary>
    public string? Saved(string key) =>
        Module.Invocations["saveDraft"].LastOrDefault(i => (string?)i.Arguments[0] == key).Arguments is { } args
            ? (string?)args[1]
            : null;

    public static JSException JsError(string message = "boom") => new(message);
}

/// <summary>An import of treeView.js that fails.</summary>
internal sealed class FailingImport() : JSRuntimeInvocationHandler<IJSObjectReference>(
    i => i.Identifier == "import" && (string?)i.Arguments[0] == "./js/treeView.js", isCatchAllHandler: false);

/// <summary>Serves the app's data files from the test fixtures; single files can be made to fail.</summary>
public sealed class FixtureFiles : HttpMessageHandler
{
    private readonly HashSet<string> _failing = new(StringComparer.Ordinal);

    public void Fail(string path) => _failing.Add(path);

    public List<string> Requested { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath.TrimStart('/');
        lock (Requested) Requested.Add(path);
        var file = path.StartsWith("data/", StringComparison.Ordinal)
            ? Path.Combine(AppContext.BaseDirectory, "Fixtures", path["data/".Length..])
            : null;
        if (_failing.Contains(path) || file is null || !File.Exists(file))
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(File.OpenRead(file)) });
    }
}
