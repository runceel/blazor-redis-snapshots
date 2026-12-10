using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace BlazorRedisSnapshots.Tests;

[TestClass]
[TestCategory("Browser")]
public sealed class ImeBrowserTests
{
    [TestMethod]
    [DataRow("workpad", new[] { "Title", "Notes", "Item text" })]
    [DataRow("note-card", new[] { "Heading", "Body" })]
    [DataRow("catalog-browser", new[] { "Keyword" })]
    public async Task Editor_NativeCompositionAndImmediateSave_RestoresCommittedChildValues(
        string editor, string[] fields)
    {
        var endpoint = Environment.GetEnvironmentVariable("SNAPSHOT_TEST_WEB");
        if (string.IsNullOrWhiteSpace(endpoint))
            Assert.Inconclusive("Set SNAPSHOT_TEST_WEB to the running local demo to exercise Chromium IME.");

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new()
        {
            Headless = true,
            Channel = Environment.GetEnvironmentVariable("SNAPSHOT_TEST_BROWSER_CHANNEL")
        });
        await using var context = await browser.NewContextAsync(new() { IgnoreHTTPSErrors = true });
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(endpoint);
        await page.GetByLabel("Editor type", new() { Exact = true }).SelectOptionAsync(editor);
        if (editor == "workpad")
            await page.GetByRole(AriaRole.Button, new() { Name = "Add item", Exact = true }).ClickAsync();

        var cdp = await context.NewCDPSessionAsync(page);
        await ComposeAndEditAsync(page.GetByLabel("Snapshot name", new() { Exact = true }), cdp);
        var name = $"IME {Guid.NewGuid():N}";
        await page.GetByLabel("Snapshot name", new() { Exact = true }).FillAsync(name);
        foreach (var field in fields)
            await ComposeAndEditAsync(page.GetByLabel(field, new() { Exact = true }), cdp);

        // The last child is still focused: clicking Save must commit its latest value before capture.
        await page.GetByRole(AriaRole.Button, new() { Name = "Save snapshot", Exact = true }).ClickAsync();
        await Expect(page.GetByText($"Saved \"{name}\" to Redis.", new() { Exact = false })).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "New blank editor", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Restore snapshots", Exact = true }).ClickAsync();
        var card = page.Locator(".snapshot-card").Filter(new()
        {
            Has = page.GetByRole(AriaRole.Heading, new() { Name = name, Exact = true })
        });
        await card.GetByRole(AriaRole.Link, new() { Name = "Restore", Exact = true }).ClickAsync();
        foreach (var field in fields)
            await Expect(page.GetByLabel(field, new() { Exact = true })).ToHaveValueAsync("てすと追加");
        Assert.IsEmpty(errors);

        await page.GetByRole(AriaRole.Link, new() { Name = "Restore snapshots", Exact = true }).ClickAsync();
        await card.GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }).ClickAsync();
        await Expect(card).ToHaveCountAsync(0);
    }

    private static async Task ComposeAndEditAsync(ILocator field, ICDPSession cdp)
    {
        await field.FocusAsync();
        foreach (var text in new[] { "t", "て", "てs", "てす", "てすt", "てすと", "テスト", "てすと" })
        {
            await cdp.SendAsync("Input.imeSetComposition", new()
            {
                ["text"] = text, ["selectionStart"] = text.Length, ["selectionEnd"] = text.Length
            });
            // Let server renders arrive during composition; the original bug needs this boundary.
            await field.Page.WaitForTimeoutAsync(150);
        }
        await cdp.SendAsync("Input.insertText", new() { ["text"] = "てすと" });
        await Expect(field).ToHaveValueAsync("てすと");
        foreach (var text in new[] { "追", "追加" })
        {
            await cdp.SendAsync("Input.imeSetComposition", new()
            {
                ["text"] = text, ["selectionStart"] = text.Length, ["selectionEnd"] = text.Length
            });
            await field.Page.WaitForTimeoutAsync(150);
        }
        await cdp.SendAsync("Input.insertText", new() { ["text"] = "追加" });
        await Expect(field).ToHaveValueAsync("てすと追加");
        await field.EvaluateAsync("element => element.setSelectionRange(2, 2)");
        await cdp.SendAsync("Input.imeSetComposition", new() { ["text"] = "中", ["selectionStart"] = 1, ["selectionEnd"] = 1 });
        await field.Page.WaitForTimeoutAsync(150);
        await cdp.SendAsync("Input.insertText", new() { ["text"] = "中" });
        await Expect(field).ToHaveValueAsync("てす中と追加");
        await field.PressAsync("Backspace");
        await Expect(field).ToHaveValueAsync("てすと追加");
    }
}
