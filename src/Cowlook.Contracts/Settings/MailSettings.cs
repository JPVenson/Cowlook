namespace Cowlook.Contracts;

public sealed record MailSettings(ListSettings List, ReadingPaneSettings ReadingPane, ComposeSettings Compose, FolderSettings Folders, ReadingSettings Reading,
    LayoutSettings Layout, IReadOnlyList<QuickStep> QuickSteps, ActionSettings Actions);
