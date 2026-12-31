using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SLHomeBudgetManager.Updates;
using SLHomeBudgetManager.ViewModels;
using SLHomeBudgetManager.Views;

namespace SLHomeBudgetManager.Data;

internal static class AboutVerifier
{
    public static int Run()
    {
        var failures = 0;

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false
            })
            .WithInterFont()
            .SetupWithoutStarting();

        try
        {
            failures += VerifyAboutTab();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL about verifier crashed: " + ex);
            failures++;
        }

        if (failures == 0)
        {
            Console.WriteLine("About verification passed.");
            return 0;
        }

        Console.Error.WriteLine(failures + " about verification check(s) failed.");
        return 1;
    }

    private static int VerifyAboutTab()
    {
        var failures = 0;
        var window = App.CreateMainWindow("dashboard", checkForUpdatesOnStartup: false);
        window.Width = 1440;
        window.Height = 980;
        window.WindowState = WindowState.Normal;
        window.Show();
        PumpUntilSettled(window);

        try
        {
            var vm = window.DataContext as MainWindowViewModel
                ?? throw new InvalidOperationException("Main window view model missing.");
            vm.OpenSettingsCommand.Execute(null);
            vm.SelectAboutTabCommand.Execute(null);
            PumpUntilSettled(window);

            failures += Expect(vm.SettingsAboutTab, "Settings About tab can be selected");
            failures += Expect(!vm.SettingsBackupTab && !vm.SettingsResetTab, "selecting About hides the other Settings tabs");
            failures += Expect(vm.ProductName == "SL Home Budget Manager", "About tab uses the product name");
            failures += Expect(vm.AboutVersionDisplay == AppVersion.Display, "About tab shows the installed AppVersion");
            failures += Expect(FindVisibleText(window, "SL Home Budget Manager"), "About tab shows the product name");
            failures += Expect(FindVisibleText(window, AppVersion.Display), "About tab shows the installed version");
            failures += Expect(FindButton(window, "About") is not null, "Settings shows the About tab");
            failures += Expect(FindButton(window, "Website") is not null, "About tab shows Website");
            failures += Expect(FindButton(window, "Releases") is not null, "About tab shows Releases");
            failures += Expect(vm.AboutCopyright == "Copyright (C) 2026 Scotty Laughton", "About tab uses the copyright line");
            failures += Expect(FindVisibleText(window, "Copyright (C) 2026 Scotty Laughton"), "About tab shows the copyright line");
            failures += Expect(
                vm.AboutLicenseNotice == "SL Home Budget Manager is free software released under the GNU General Public License v3.0. It comes with ABSOLUTELY NO WARRANTY. You can redistribute and modify it under the terms of the GPL-3.0.",
                "About tab uses the GPL-3.0 notice");
            failures += Expect(FindVisibleText(window, vm.AboutLicenseNotice), "About tab shows the GPL-3.0 notice");
            failures += Expect(FindButton(window, "View licence") is not null, "About tab shows View licence");
            failures += Expect(
                MainWindowViewModel.LicenseUrl == "https://github.com/codeowl1/SLHomeBudgetManager/blob/main/LICENSE",
                "View licence opens the repository LICENSE file");
            failures += Expect(FindVisibleImage(window), "About tab shows the app icon");
            failures += Expect(TabsFitOnOneRow(window), "all five Settings tabs fit on one row");
            failures += Expect(MainWindowViewModel.GitHubPageUrl == "https://github.com/codeowl1/SLHomeBudgetManager", "Website button uses the repository URL");
            failures += Expect(MainWindowViewModel.ReleasesPageUrl == "https://github.com/codeowl1/SLHomeBudgetManager/releases", "Releases button uses the releases URL");
        }
        finally
        {
            window.Close();
        }

        return failures;
    }

    private static bool TabsFitOnOneRow(MainWindow window)
    {
        var tabs = new List<Button>();
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Button button
                && button.IsEffectivelyVisible
                && button.Classes.Contains("settings-tab"))
            {
                tabs.Add(button);
            }
        }

        if (tabs.Count != 5)
        {
            return false;
        }

        var center = tabs[0].Bounds.Y + (tabs[0].Bounds.Height / 2);
        var right = 0d;
        for (var i = 0; i < tabs.Count; i++)
        {
            var tabCenter = tabs[i].Bounds.Y + (tabs[i].Bounds.Height / 2);
            if (Math.Abs(tabCenter - center) > 8)
            {
                return false;
            }

            right = Math.Max(right, tabs[i].Bounds.Right);
        }

        return right <= 572;
    }

    private static bool FindVisibleText(MainWindow window, string text)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is TextBlock block
                && block.IsEffectivelyVisible
                && string.Equals(block.Text, text, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool FindVisibleImage(MainWindow window)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Image image
                && image.IsEffectivelyVisible
                && image.Bounds.Width > 0
                && string.Equals(AutomationProperties.GetName(image), "App icon", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static Button? FindButton(MainWindow window, string automationName)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Button button
                && button.IsEffectivelyVisible
                && string.Equals(AutomationProperties.GetName(button), automationName, StringComparison.Ordinal))
            {
                return button;
            }
        }

        return null;
    }

    private static void PumpUntilSettled(MainWindow window)
    {
        for (var i = 0; i < 12; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static int Expect(bool condition, string name)
    {
        if (condition)
        {
            Console.WriteLine("PASS " + name);
            return 0;
        }

        Console.Error.WriteLine("FAIL " + name);
        return 1;
    }
}
