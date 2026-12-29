namespace Cowlook.Contracts;

public sealed record MailSettingsPatch(ListSettingsPatch? List = null, ReadingPaneSettings? ReadingPane = null, ComposeSettingsPatch? Compose = null,
    FolderSettingsPatch? Folders = null, ReadingSettingsPatch? Reading = null, LayoutSettingsPatch? Layout = null, IReadOnlyList<QuickStep>? QuickSteps = null,
    ActionSettingsPatch? Actions = null);
