using System;

namespace Rise.GitHub;

public sealed class GitHubProvider : IGitHubProvider
{
    public Uri FeedbackUri { get; } = new("https://github.com/raynedotstudio/rise-media-player/issues/new/choose");
}
