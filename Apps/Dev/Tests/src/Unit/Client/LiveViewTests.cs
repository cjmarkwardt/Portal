namespace Markwardt.Portal.Dev.Tests;

public sealed class LiveViewTests
{
    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "No.")]
    [InlineData(HttpStatusCode.NotFound, "No.")]
    [InlineData(HttpStatusCode.InternalServerError, "No.|content")]
    [InlineData(null, "No.|content")]
    public async Task WhatIsRefusedLaterIsNoLongerShown(HttpStatusCode? status, string expected)
    {
        Mock<IDevState> state = new();
        state.Setup(item => item.Load(It.IsAny<CancellationToken>())).ReturnsAsync(new Session());
        ServiceCollection services = new();
        services.AddSingleton(state.Object);
        services.AddSingleton(Mock.Of<IDevApi>());
        services.AddSingleton<NavigationManager, FakeNavigation>();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using HtmlRenderer renderer = new(provider, NullLoggerFactory.Instance);
        DevError? refusal = null;
        View? view = null;

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            HtmlRootComponent shown = await renderer.RenderComponentAsync<View>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(View.Loading)] = () => refusal is null ? Task.CompletedTask : Task.FromException(refusal),
                [nameof(View.Made)] = (Action<View>)(made => view = made),
            }));
            Assert.Equal("content", shown.ToHtmlString());

            refusal = new("No.", status);
            await view!.Reload();
            Assert.Equal(expected, shown.ToHtmlString());
        });
    }

    [Fact]
    public async Task AViewFollowsWhatItShowsFromWhatItWasLoadedWithUntilItIsGone()
    {
        Mock<IDevState> state = new();
        state.Setup(item => item.Load(It.IsAny<CancellationToken>())).ReturnsAsync(new Session());
        state.SetupGet(item => item.Version).Returns(7);
        ServiceCollection services = new();
        services.AddSingleton(state.Object);
        services.AddSingleton(Mock.Of<IDevApi>());
        services.AddSingleton<NavigationManager, FakeNavigation>();
        View? view = null;
        await using (ServiceProvider provider = services.BuildServiceProvider())
        {
            await using HtmlRenderer renderer = new(provider, NullLoggerFactory.Instance);
            await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<View>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                // What changes while it loads must be told of afterwards.
                [nameof(View.Loading)] = () =>
                {
                    state.SetupGet(item => item.Version).Returns(8);
                    return Task.CompletedTask;
                },
                [nameof(View.Made)] = (Action<View>)(made => view = made),
            })));

            state.Verify(item => item.Follow(view!, new Watched(), 7, It.IsAny<Action>()), Times.Once);
            state.Verify(item => item.Unfollow(It.IsAny<object>()), Times.Never);
        }

        state.Verify(item => item.Unfollow(view!), Times.Once);
    }

    private sealed class View : LiveView
    {
        [Parameter]
        public Func<Task> Loading { get; set; } = default!;

        [Parameter]
        public Action<View> Made { get; set; } = default!;

        protected override void OnInitialized()
        {
            Made(this);
            base.OnInitialized();
        }

        protected override Task Load()
            => Loading();

        protected override void BuildRenderTree(RenderTreeBuilder builder)
            => builder.AddContent(0, string.Join('|', new[] { Problem, Loaded ? "content" : null }.OfType<string>()));
    }

    private sealed class FakeNavigation : NavigationManager
    {
        public FakeNavigation()
            => Initialize("http://dev.test/", "http://dev.test/");
    }
}
