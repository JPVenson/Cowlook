namespace Cowlook.Contracts;

/// <summary>Null members are not written, so a patch names only what changes. False and zero are explicit choices.</summary>
public sealed record ViewSettingsPatch(
    AppearanceSettingsPatch? Appearance = null, GeneralSettingsPatch? General = null, MailSettingsPatch? Mail = null, CalendarSettingsPatch? Calendar = null,
    ViewState? ViewState = null);
