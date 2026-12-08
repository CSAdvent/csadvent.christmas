using CSAdvent.Web.Auth;
using Microsoft.AspNetCore.Mvc;

namespace CSAdvent.Web.Manage;

/// <summary>What the Link button on an unlinked author's row posts. A plain form, because there's one per author.</summary>
public sealed class AuthorLinkForm
{
    public string Key { get; set; } = "";

    public string? Login { get; set; }

    /// <summary>The list's search when the button was pressed, so the page comes back to it.</summary>
    public string? Q { get; set; }

    /// <summary>Whether the list showed only authors without a GitHub account.</summary>
    public bool Unlinked { get; set; }
}

public static class AuthorEndpoints
{
    public static WebApplication MapAuthors(this WebApplication app)
    {
        // Binding a form makes these check the antiforgery token.
        app.MapPost("/manage/authors/link", async ([FromForm] AuthorLinkForm form, AuthorService authors, CancellationToken cancellationToken) =>
            {
                var (outcome, _) = await authors.LinkAsync(form.Key, form.Login ?? "", cancellationToken);
                return Results.LocalRedirect(ListPage(form.Q, form.Unlinked, outcome switch
                {
                    AuthorLinkOutcome.Linked => "linked",
                    AuthorLinkOutcome.NoSuchAccount => "no-account",
                    AuthorLinkOutcome.GitHubUnavailable => "github-unavailable",
                    _ => "no-author",
                }));
            })
            .RequireAuthorization(AdventPolicies.Admin);

        return app;
    }

    /// <summary>
    /// The authors page, searched and filtered as it was, saying what just happened. Organizers link one author after another
    /// from a filtered list, so the Link button mustn't lose the filter.
    /// </summary>
    public static string ListPage(string? q, bool unlinked, string done)
    {
        var query = string.IsNullOrWhiteSpace(q) ? "" : $"q={Uri.EscapeDataString(q)}&";
        if (unlinked)
        {
            query += "unlinked=true&";
        }

        return $"/manage/authors?{query}done={done}";
    }
}
