namespace Jellyfin.Plugin.HomeSectionsPlus.HomeScreen;

/// <summary>
/// Payload passed by Home Screen Sections into a results method. HSS builds it from a JObject
/// with <c>UserId</c> (the requesting user) and <c>AdditionalData</c> (the string the section was
/// registered with).
/// </summary>
public sealed class SectionPayload
{
    /// <summary>Gets or sets the id of the user requesting the home screen.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets the section-specific value given at registration.</summary>
    public string? AdditionalData { get; set; }
}
