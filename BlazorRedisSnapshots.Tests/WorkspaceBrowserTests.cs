using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace BlazorRedisSnapshots.Tests;

[TestClass]
[TestCategory("Browser")]
public sealed class WorkspaceBrowserTests
{
    [TestMethod]
    [DataRow("Onboarding", new[] { "Employee name", "Onboarding notes", "Task title" })]
    [DataRow("Profile", new[] { "Full name", "Job title", "Location", "Manager", "Profile notes" })]
    [DataRow("Employees", new[] { "Name or role" })]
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
        await page.GetByRole(AriaRole.Link, new() { Name = editor, Exact = true }).ClickAsync();
        if (editor == "Onboarding")
            await page.GetByRole(AriaRole.Button, new() { Name = "Add task", Exact = true }).ClickAsync();

        var cdp = await context.NewCDPSessionAsync(page);
        await ComposeAndEditAsync(page.GetByLabel("Snapshot name", new() { Exact = true }), cdp);
        var name = $"IME {Guid.NewGuid():N}";
        await page.GetByLabel("Snapshot name", new() { Exact = true }).FillAsync(name);
        foreach (var field in fields)
            await ComposeAndEditAsync(page.GetByLabel(field, new() { Exact = true }), cdp, editor == "Employees");
        if (editor == "Employees")
        {
            var keyword = page.GetByLabel("Name or role", new() { Exact = true });
            await keyword.PressAsync("Enter");
            await Expect(page.GetByTestId("directory-applied")).ToContainTextAsync("\"てすと追加\"");
            await keyword.FillAsync("日本語");
            await page.GetByRole(AriaRole.Button, new() { Name = "Search employees", Exact = true }).ClickAsync();
            await Expect(page.GetByTestId("directory-applied")).ToContainTextAsync("\"日本語\"");
            await keyword.FillAsync("");
            await ComposeAndEditAsync(keyword, cdp);
        }
        if (editor == "Onboarding")
            await page.GetByLabel("Mark task complete", new() { Exact = true }).CheckAsync();

        // The last child is still focused: clicking Save must commit its latest value before capture.
        await page.GetByRole(AriaRole.Button, new() { Name = "Save snapshot", Exact = true }).ClickAsync();
        await Expect(page.GetByText($"Saved \"{name}\" to Redis.", new() { Exact = false })).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "New workspace", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Saved workspaces", Exact = true }).ClickAsync();
        var card = page.Locator(".snapshot-card").Filter(new()
        {
            Has = page.GetByRole(AriaRole.Heading, new() { Name = name, Exact = true })
        });
        await card.GetByRole(AriaRole.Button, new() { Name = "Restore here", Exact = true }).ClickAsync();
        Assert.AreEqual("/restore", new Uri(page.Url).AbsolutePath);
        var inline = page.GetByTestId("inline-workspace");
        foreach (var field in fields)
            await Expect(inline.GetByLabel(field, new() { Exact = true })).ToHaveValueAsync("てすと追加");
        await inline.GetByLabel(fields[0], new() { Exact = true }).FillAsync("Inline-only edit");
        await card.GetByRole(AriaRole.Link, new() { Name = "Open restored page", Exact = true }).ClickAsync();
        foreach (var field in fields)
            await Expect(page.GetByLabel(field, new() { Exact = true })).ToHaveValueAsync("てすと追加");
        Assert.AreEqual(editor switch
        {
            "Employees" => "/employees", "Profile" => "/profile", _ => "/onboarding"
        }, new Uri(page.Url).AbsolutePath);
        if (editor == "Onboarding")
            await Expect(page.GetByLabel("Mark task complete", new() { Exact = true })).ToBeCheckedAsync();
        Assert.IsEmpty(errors);

        await page.GetByLabel(fields[0], new() { Exact = true }).FillAsync("Page-only edit");
        await page.GetByRole(AriaRole.Link, new() { Name = "Saved workspaces", Exact = true }).ClickAsync();
        await card.GetByRole(AriaRole.Button, new() { Name = "Restore here", Exact = true }).ClickAsync();
        await Expect(inline.GetByLabel(fields[0], new() { Exact = true })).ToHaveValueAsync("てすと追加");
        await card.GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }).ClickAsync();
        await Expect(card).ToHaveCountAsync(0);
    }

    [TestMethod]
    public async Task Directory_DetailHistoryAndBothRestores_PreserveSearchContextWithoutSharingPreviewState()
    {
        var endpoint = Environment.GetEnvironmentVariable("SNAPSHOT_TEST_WEB")?.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(endpoint))
            Assert.Inconclusive("Set SNAPSHOT_TEST_WEB to the running local demo.");
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new()
        {
            Headless = true, Channel = Environment.GetEnvironmentVariable("SNAPSHOT_TEST_BROWSER_CHANNEL")
        });
        await using var context = await browser.NewContextAsync(new() { IgnoreHTTPSErrors = true });
        var page = await context.NewPageAsync();
        await page.GotoAsync(endpoint + "/profile");
        await page.GetByLabel("Full name", new() { Exact = true }).FillAsync("Separate profile draft");
        await page.GetByRole(AriaRole.Link, new() { Name = "Employees", Exact = true }).ClickAsync();
        await Expect(page.GetByTestId("directory-applied")).ToHaveCountAsync(0);
        await page.GetByLabel("Name or role", new() { Exact = true }).FillAsync("No matching colleague");
        await page.GetByRole(AriaRole.Button, new() { Name = "Search employees", Exact = true }).ClickAsync();
        await Expect(page.GetByTestId("directory-applied")).ToContainTextAsync("0 employees");
        await page.GetByLabel("Name or role", new() { Exact = true }).FillAsync("engineer");
        await page.GetByLabel("Department", new() { Exact = true }).SelectOptionAsync("Engineering");
        await page.GetByRole(AriaRole.Button, new() { Name = "Search employees", Exact = true }).ClickAsync();
        await Expect(page.Locator(".employee-result")).ToHaveCountAsync(2);
        await page.GetByLabel("Name or role", new() { Exact = true }).FillAsync("Mina");
        await page.GetByRole(AriaRole.Button, new() { Name = "View Mina Rowan", Exact = true }).ClickAsync();
        var detail = page.Locator("[data-child='employee-detail'][data-employee-id='EMP-1002']");
        await Expect(detail).ToBeVisibleAsync();
        await Expect(page).ToHaveURLAsync(endpoint + "/employees/EMP-1002");
        await page.GoBackAsync();
        await Expect(page.GetByLabel("Name or role", new() { Exact = true })).ToHaveValueAsync("Mina");
        await Expect(page.GetByTestId("directory-applied")).ToContainTextAsync("\"engineer\" in Engineering");
        await Expect(page.Locator(".employee-result.selected")).ToHaveAttributeAsync("data-employee-id", "EMP-1002");
        await page.GoForwardAsync();
        await Expect(detail).ToBeVisibleAsync();

        var name = $"Detail {Guid.NewGuid():N}";
        await page.GetByLabel("Snapshot name", new() { Exact = true }).FillAsync(name);
        await page.GetByRole(AriaRole.Button, new() { Name = "Save snapshot", Exact = true }).ClickAsync();
        await Expect(page.GetByText($"Saved \"{name}\" to Redis.", new() { Exact = false })).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Profile", Exact = true }).ClickAsync();
        await Expect(page.GetByLabel("Full name", new() { Exact = true })).ToHaveValueAsync("Separate profile draft");
        await page.GetByRole(AriaRole.Link, new() { Name = "Saved workspaces", Exact = true }).ClickAsync();
        var card = page.Locator(".snapshot-card").Filter(new()
        {
            Has = page.GetByRole(AriaRole.Heading, new() { Name = name, Exact = true })
        });
        var id = await card.GetAttributeAsync("data-snapshot-id");
        await card.GetByRole(AriaRole.Button, new() { Name = "Restore here", Exact = true }).ClickAsync();
        Assert.AreEqual("/restore", new Uri(page.Url).AbsolutePath);
        var inline = page.GetByTestId("inline-workspace");
        await Expect(inline.Locator("[data-employee-id='EMP-1002']")).ToBeVisibleAsync();
        await inline.GetByRole(AriaRole.Button, new() { Name = "Back to employees", Exact = true }).ClickAsync();
        await Expect(inline.GetByLabel("Name or role", new() { Exact = true })).ToHaveValueAsync("Mina");
        await Expect(inline.GetByTestId("directory-applied")).ToContainTextAsync("\"engineer\" in Engineering");
        await inline.GetByRole(AriaRole.Button, new() { Name = "View Avery Vale", Exact = true }).ClickAsync();
        Assert.AreEqual("/restore", new Uri(page.Url).AbsolutePath);
        await card.GetByRole(AriaRole.Link, new() { Name = "Open restored page", Exact = true }).ClickAsync();
        await Expect(detail).ToBeVisibleAsync();
        Assert.AreEqual("/employees/EMP-1002", new Uri(page.Url).AbsolutePath);
        await page.GetByRole(AriaRole.Button, new() { Name = "Back to employees", Exact = true }).ClickAsync();
        await Expect(page).ToHaveURLAsync(endpoint + "/employees");
        await Expect(page.GetByLabel("Name or role", new() { Exact = true })).ToHaveValueAsync("Mina");
        await Expect(page.Locator(".employee-result")).ToHaveCountAsync(2);
        await page.GetByRole(AriaRole.Link, new() { Name = "Saved workspaces", Exact = true }).ClickAsync();
        await card.GetByRole(AriaRole.Button, new() { Name = "Restore here", Exact = true }).ClickAsync();
        await Expect(inline.Locator("[data-employee-id='EMP-1002']")).ToBeVisibleAsync();
        await page.GotoAsync(endpoint + $"/restore?snapshot={id}");
        await Expect(inline.Locator("[data-employee-id='EMP-1002']")).ToBeVisibleAsync();
        await inline.GetByRole(AriaRole.Button, new() { Name = "Back to employees", Exact = true }).ClickAsync();
        await inline.GetByRole(AriaRole.Button, new() { Name = "View Avery Vale", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Saved workspaces", Exact = true }).ClickAsync();
        await Expect(page).ToHaveURLAsync(endpoint + "/restore");
        await page.GoBackAsync();
        await Expect(inline.Locator("[data-employee-id='EMP-1002']")).ToBeVisibleAsync();
        await card.GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }).ClickAsync();
        await Expect(card).ToHaveCountAsync(0);

        var direct = await context.NewPageAsync();
        await direct.GotoAsync(endpoint + "/employees/EMP-1001");
        await Expect(direct.Locator("[data-child='employee-detail'][data-employee-id='EMP-1001']")).ToBeVisibleAsync();
        await direct.GetByRole(AriaRole.Button, new() { Name = "Back to employees", Exact = true }).ClickAsync();
        await Expect(direct.Locator(".employee-result")).ToHaveCountAsync(6);
        await direct.GetByRole(AriaRole.Link, new() { Name = "Profile", Exact = true }).ClickAsync();
        await Expect(direct.GetByLabel("Full name", new() { Exact = true })).ToHaveValueAsync("");
        await direct.GotoAsync(endpoint + "/employees/EMP-9999");
        await Expect(direct.GetByRole(AriaRole.Alert)).ToBeVisibleAsync();
        await Expect(direct.Locator("[data-component]")).ToHaveCountAsync(0);
        await direct.GotoAsync(endpoint + "/employees?snapshot=invalid");
        await Expect(direct.GetByRole(AriaRole.Alert)).ToContainTextAsync("invalid ID");
        await direct.GotoAsync(endpoint + $"/employees/EMP-1002?snapshot={id}");
        await Expect(direct.GetByRole(AriaRole.Alert)).ToContainTextAsync("unavailable");
        await Expect(direct.Locator("[data-component]")).ToHaveCountAsync(0);
    }

    private static async Task ComposeAndEditAsync(ILocator field, ICDPSession cdp, bool verifyComposingEnter = false)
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
        if (verifyComposingEnter)
        {
            foreach (var type in new[] { "keyDown", "keyUp" })
                await cdp.SendAsync("Input.dispatchKeyEvent", new()
                {
                    ["type"] = type, ["key"] = "Enter", ["code"] = "Enter",
                    ["windowsVirtualKeyCode"] = 13, ["nativeVirtualKeyCode"] = 13
                });
            await field.Page.WaitForTimeoutAsync(150);
            await Expect(field.Page.GetByTestId("directory-applied")).ToHaveCountAsync(0);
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
