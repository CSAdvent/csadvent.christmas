using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CSAdvent.Web.Manage;

/// <summary>
/// Whether an archive author looks like someone else, for suggesting "also wrote as": a word of a name in common (a surname,
/// usually, whatever its accents or punctuation, so "Lukas Lansky" and "Lukáš Lánský" match), or a site their posts are on (so
/// "Sadukie" and "Sarah Dutkiewicz" match on sadukie.com). Only a suggestion: a company blog has many authors.
/// </summary>
public static partial class AuthorResemblance
{
    /// <summary>Hosts where the first part of a post's path is whose it is: dev.to/kelsonball, medium.com/@ada, github.com/ada.</summary>
    private static readonly HashSet<string> AccountHosts = new(StringComparer.Ordinal) { "dev.to", "medium.com", "github.com", "gist.github.com", "hashnode.com", "substack.com" };

    /// <summary>Hosts whose post addresses don't say whose they are, so sharing one says nothing.</summary>
    private static readonly HashSet<string> SharedHosts = new(StringComparer.Ordinal) { "linkedin.com", "youtube.com", "m.youtube.com", "youtu.be", "twitter.com", "x.com", "codeproject.com", "c-sharpcorner.com" };

    /// <summary>Words that are in many names without saying whose they are.</summary>
    private static readonly HashSet<string> CommonWords = new(StringComparer.Ordinal) { "aka", "the", "and", "van", "von", "der", "den", "del", "dos", "das" };

    /// <summary>Whether the candidate shares a word of a name or a site with an author who's written under the names, with the posts.</summary>
    public static bool Resembles(IEnumerable<string> names, IEnumerable<string?> postUrls, AuthorRow candidate) =>
        Words([candidate.Name]).Overlaps(Words(names))
        || Sites(candidate.Seasons.Select(s => s.PostUrl)).Intersect(Sites(postUrls)).Any();

    /// <summary>The words of names that could say whose they are: without case, accents or punctuation, and longer than two letters.</summary>
    public static HashSet<string> Words(IEnumerable<string> names) =>
        [.. names
            .SelectMany(name => WordPattern().Matches(FoldAccents(name.ToLowerInvariant())).Select(m => m.Value))
            .Where(word => word.Length > 2 && !CommonWords.Contains(word))];

    /// <summary>The sites posts are on (<see cref="Site"/>), each once, in order of first use.</summary>
    public static IReadOnlyList<string> Sites(IEnumerable<string?> postUrls) => [.. postUrls.Select(Site).OfType<string>().Distinct()];

    /// <summary>
    /// The site a post is on, as it would tell whose it is: its host without <c>www.</c>, with the account on hosts that have
    /// one (<c>dev.to/kelsonball</c>), or null for a host that doesn't say (<c>youtube.com</c>).
    /// </summary>
    public static string? Site(string? postUrl)
    {
        if (!Uri.TryCreate(postUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            return null;
        }

        var host = uri.Host.ToLowerInvariant();
        host = host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
        if (SharedHosts.Contains(host))
        {
            return null;
        }

        if (!AccountHosts.Contains(host))
        {
            return host;
        }

        var account = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return account is null ? null : $"{host}/{account.ToLowerInvariant()}";
    }

    private static string FoldAccents(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    [GeneratedRegex(@"[\p{L}\p{Nd}]+")]
    private static partial Regex WordPattern();
}
