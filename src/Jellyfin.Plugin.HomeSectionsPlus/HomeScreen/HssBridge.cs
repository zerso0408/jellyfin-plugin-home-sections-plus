using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeSectionsPlus.HomeScreen;

/// <summary>A section to register with Home Screen Sections.</summary>
/// <param name="Id">CSS-safe section id.</param>
/// <param name="DisplayText">Title shown on the home screen.</param>
/// <param name="AdditionalData">Value handed back to the results method.</param>
/// <param name="ResultsClass">Class with a public <c>GetResults(SectionPayload)</c> method.</param>
public sealed record SectionDefinition(string Id, string DisplayText, string AdditionalData, Type ResultsClass);

/// <summary>What HSS' own settings say about one section.</summary>
/// <param name="Id">Section id.</param>
/// <param name="InAdminTable">The section has a row in HSS' admin section table.</param>
/// <param name="AdminEnabled">That row is enabled.</param>
/// <param name="AllowUserOverride">Users may switch it off themselves; new sections are then not forced on.</param>
/// <param name="EnabledForUser">The section is in the user's enabled sections (null if unknown).</param>
public sealed record SectionVisibility(string Id, bool InAdminTable, bool AdminEnabled, bool AllowUserOverride, bool? EnabledForUser);

/// <summary>
/// Talks to the "Home Screen Sections" (HSS) plugin purely by reflection: HSS lives in its own
/// <see cref="AssemblyLoadContext"/> and its registration payload is a Newtonsoft <c>JObject</c>,
/// which is created through the exact type HSS exposes, so there is no compile-time dependency.
///
/// Registering the same id again replaces the earlier registration in HSS, which is what allows
/// sections to be (re-)registered whenever the configuration is saved.
/// </summary>
public sealed class HssBridge
{
    private const string HssMarker = ".HomeScreenSections";
    private const string PluginInterfaceTypeName = "Jellyfin.Plugin.HomeScreenSections.PluginInterface";

    private readonly ILogger<HssBridge> _logger;
    private readonly object _lock = new();

    private Assembly? _hss;
    private MethodInfo? _register;
    private MethodInfo? _parse;
    private MethodInfo? _unregister;
    private readonly HashSet<string> _registeredIds = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="HssBridge"/> class.
    /// </summary>
    public HssBridge(ILogger<HssBridge> logger)
    {
        _logger = logger;
    }

    /// <summary>Gets a value indicating whether HSS has been found.</summary>
    public bool IsConnected => _register is not null;

    /// <summary>
    /// Gets a value indicating whether HSS offers the interface added in the fork (API version 2):
    /// "enabledByDefault" / "lockForUsers" on registration, its own cache clearing, and
    /// <c>UnregisterSection</c>. Without it the plugin falls back to editing HSS' settings itself.
    /// </summary>
    public bool HasNativeApi => _unregister is not null;

    /// <summary>Gets the ids currently registered with HSS.</summary>
    public IReadOnlyCollection<string> RegisteredIds
    {
        get
        {
            lock (_lock)
            {
                return _registeredIds.ToArray();
            }
        }
    }

    /// <summary>Looks for the loaded HSS assembly. Returns true once it is found.</summary>
    public bool TryConnect()
    {
        lock (_lock)
        {
            if (IsConnected)
            {
                return true;
            }

            Assembly? hss = AssemblyLoadContext.All
                .SelectMany(alc => alc.Assemblies)
                .FirstOrDefault(a => a.FullName?.Contains(HssMarker, StringComparison.Ordinal) ?? false);

            if (hss is null)
            {
                return false;
            }

            Type? pluginInterface = hss.GetType(PluginInterfaceTypeName);
            MethodInfo? register = pluginInterface?.GetMethod("RegisterSection", BindingFlags.Public | BindingFlags.Static);

            if (register is null)
            {
                _logger.LogWarning(
                    "HomeSectionsPlus: found HSS assembly '{Assembly}' but not {Type}.RegisterSection(...). HSS API may have changed.",
                    hss.GetName().Name,
                    PluginInterfaceTypeName);
                return false;
            }

            MethodInfo? parse = register.GetParameters()[0].ParameterType
                .GetMethod("Parse", BindingFlags.Public | BindingFlags.Static, new[] { typeof(string) });

            if (parse is null)
            {
                _logger.LogWarning("HomeSectionsPlus: HSS RegisterSection payload type has no static Parse(string).");
                return false;
            }

            _hss = hss;
            _register = register;
            _parse = parse;
            _unregister = pluginInterface?.GetMethod(
                "UnregisterSection",
                BindingFlags.Public | BindingFlags.Static,
                new[] { typeof(string) });

            _logger.LogInformation(
                "HomeSectionsPlus: found 'Home Screen Sections' ({Assembly} {Version}), {Api}.",
                hss.GetName().Name,
                hss.GetName().Version,
                HasNativeApi ? "using its section API" : "older version without section API, using fallback");
            return true;
        }
    }

    /// <summary>
    /// Registers (or re-registers) the given sections. Requires <see cref="TryConnect"/> first.
    /// With <paramref name="enableForAllUsers"/>, a HSS that has the section API sets each new
    /// section up once as enabled and locked for users; older HSS versions ignore the option.
    /// </summary>
    public void Register(IReadOnlyList<SectionDefinition> sections, bool enableForAllUsers = false)
    {
        lock (_lock)
        {
            if (_register is null || _parse is null || _hss is null)
            {
                return;
            }

            string assemblyName = typeof(Plugin).Assembly.FullName!;
            var names = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (SectionDefinition section in sections)
            {
                try
                {
                    // No "route" key: HSS' client JS treats a present (even null) Route / OriginalPayload as
                    // reason to build a header link and then calls the router with a null item, which breaks
                    // the whole home tab. Leaving it out makes HSS skip that code path.
                    var payload = new Dictionary<string, object?>
                    {
                        ["id"] = section.Id,
                        ["displayText"] = section.DisplayText,
                        ["limit"] = 1,
                        ["additionalData"] = section.AdditionalData,
                        ["resultsAssembly"] = assemblyName,
                        ["resultsClass"] = section.ResultsClass.FullName,
                        ["resultsMethod"] = "GetResults",
                        ["enabledByDefault"] = enableForAllUsers,
                        ["lockForUsers"] = enableForAllUsers
                    };

                    object jObject = _parse.Invoke(null, new object[] { JsonSerializer.Serialize(payload) })!;
                    _register.Invoke(null, new[] { jObject });
                    names[section.Id] = section.DisplayText;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "HomeSectionsPlus: registering section '{Id}' failed.", section.Id);
                }
            }

            _registeredIds.UnionWith(names.Keys);
            _logger.LogInformation(
                "HomeSectionsPlus: registered {Count} section(s): {Ids}.",
                names.Count,
                string.Join(", ", names.Keys));

            InjectSectionNames(_hss, names);
        }
    }

    /// <summary>
    /// Removes sections from HSS, so switched-off sections disappear from HSS' list right away.
    /// Only works with a HSS that has the section API; otherwise does nothing (such sections stay
    /// known to HSS until a restart, but return no items).
    /// </summary>
    public void Unregister(IEnumerable<string> sectionIds)
    {
        lock (_lock)
        {
            if (_unregister is null)
            {
                return;
            }

            foreach (string id in sectionIds.ToArray())
            {
                try
                {
                    _unregister.Invoke(null, new object[] { id });
                    _registeredIds.Remove(id);
                    _logger.LogInformation("HomeSectionsPlus: removed section '{Id}' from Home Screen Sections.", id);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "HomeSectionsPlus: removing section '{Id}' failed.", id);
                }
            }
        }
    }

    /// <summary>
    /// Fallback for HSS versions without the section API.
    /// Makes sure every given section is switched on for all users in HSS' own settings: it gets a
    /// row in HSS' section table (added at the end, like HSS' "Add Section" does), that row is
    /// enabled and "Allow User Override" is off, so HSS adds it to every user's enabled sections.
    /// Order, view mode and other row settings the admin chose are left alone. HSS' configuration
    /// is only saved when something actually changed.
    /// </summary>
    public void EnableForAllUsers(IReadOnlyCollection<string> sectionIds)
    {
        lock (_lock)
        {
            if (_hss is null || sectionIds.Count == 0)
            {
                return;
            }

            try
            {
                object? hssPlugin = _hss.GetType("Jellyfin.Plugin.HomeScreenSections.HomeScreenSectionsPlugin")?
                    .GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?
                    .GetValue(null);
                object? hssConfig = hssPlugin?.GetType().GetProperty("Configuration")?.GetValue(hssPlugin);
                PropertyInfo? settingsProp = hssConfig?.GetType().GetProperty("SectionSettings");
                Type? rowType = settingsProp?.PropertyType.GetElementType();
                MethodInfo? save = hssPlugin?.GetType().GetMethod("SaveConfiguration", Type.EmptyTypes);

                if (hssPlugin is null || hssConfig is null || settingsProp is null || rowType is null || save is null)
                {
                    _logger.LogWarning("HomeSectionsPlus: could not reach HSS' section settings; sections were not switched on for all users.");
                    return;
                }

                PropertyInfo idProp = rowType.GetProperty("SectionId")!;
                PropertyInfo enabledProp = rowType.GetProperty("Enabled")!;
                PropertyInfo overrideProp = rowType.GetProperty("AllowUserOverride")!;
                PropertyInfo orderProp = rowType.GetProperty("OrderIndex")!;

                var rows = ((settingsProp.GetValue(hssConfig) as Array) ?? Array.CreateInstance(rowType, 0)).Cast<object>().ToList();
                int nextOrder = rows.Count == 0 ? 0 : rows.Max(r => (int)(orderProp.GetValue(r) ?? 0)) + 10;
                var changed = new List<string>();

                foreach (string id in sectionIds)
                {
                    object? row = rows.FirstOrDefault(r => string.Equals(idProp.GetValue(r) as string, id, StringComparison.Ordinal));

                    if (row is null)
                    {
                        row = Activator.CreateInstance(rowType)!;
                        idProp.SetValue(row, id);
                        rowType.GetProperty("LowerLimit")?.SetValue(row, 1);
                        rowType.GetProperty("UpperLimit")?.SetValue(row, 1);
                        orderProp.SetValue(row, nextOrder);
                        nextOrder += 10;
                        enabledProp.SetValue(row, true);
                        overrideProp.SetValue(row, false);
                        rows.Add(row);
                        changed.Add(id + " (neu)");
                        continue;
                    }

                    if (enabledProp.GetValue(row) is not true || overrideProp.GetValue(row) is not false)
                    {
                        enabledProp.SetValue(row, true);
                        overrideProp.SetValue(row, false);
                        changed.Add(id);
                    }
                }

                if (changed.Count == 0)
                {
                    return;
                }

                Array updated = Array.CreateInstance(rowType, rows.Count);
                for (int i = 0; i < rows.Count; i++)
                {
                    updated.SetValue(rows[i], i);
                }

                settingsProp.SetValue(hssConfig, updated);
                save.Invoke(hssPlugin, null);

                _logger.LogInformation(
                    "HomeSectionsPlus: switched on for all users in Home Screen Sections: {Ids}.",
                    string.Join(", ", changed));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "HomeSectionsPlus: switching sections on for all users in Home Screen Sections failed.");
            }
        }
    }

    /// <summary>
    /// Drops HSS' cached per-user section lists, so the next home screen request builds them again
    /// with our sections in them. HSS keeps one list per user and extends it by an hour on every
    /// request, and only clears it when its own settings are saved through its config page. So a
    /// list built before our sections were registered (e.g. right after a server start) would
    /// otherwise hide them for as long as people keep using the home screen.
    /// Uses HSS' own <c>HomeScreenSectionService.InvalidateUserCaches</c>. Best effort, never throws.
    /// </summary>
    public void InvalidateHssCache()
    {
        lock (_lock)
        {
            if (_hss is null)
            {
                return;
            }

            try
            {
                Type? pluginType = _hss.GetType("Jellyfin.Plugin.HomeScreenSections.HomeScreenSectionsPlugin");

                // Preferred: the public service method.
                object? hssPlugin = pluginType?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                object? serviceProvider = hssPlugin?.GetType()
                    .GetProperty("ServiceProvider", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?
                    .GetValue(hssPlugin);
                Type? serviceType = _hss.GetType("Jellyfin.Plugin.HomeScreenSections.Services.HomeScreenSectionService");
                object? service = serviceType is not null && serviceProvider is IServiceProvider sp ? sp.GetService(serviceType) : null;
                MethodInfo? invalidate = serviceType?.GetMethod("InvalidateUserCaches", new[] { typeof(Guid?) });

                if (service is not null && invalidate is not null)
                {
                    invalidate.Invoke(service, new object?[] { null });
                    _logger.LogInformation("HomeSectionsPlus: cleared Home Screen Sections' section cache.");
                    return;
                }

                // Fallback: HSS' internal static helper that does the same.
                MethodInfo? helper = pluginType?.GetMethod("InvalidateSectionCaches", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (helper is not null)
                {
                    helper.Invoke(null, new object?[] { null });
                    _logger.LogInformation("HomeSectionsPlus: cleared Home Screen Sections' section cache.");
                    return;
                }

                _logger.LogWarning(
                    "HomeSectionsPlus: could not clear Home Screen Sections' section cache (method not found). "
                    + "New sections may only appear after the home screen has been unused for an hour.");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "HomeSectionsPlus: clearing Home Screen Sections' section cache failed.");
            }
        }
    }

    /// <summary>
    /// Read-only check of why a section would or would not show for a user. HSS only shows a
    /// section if (1) it has a row in HSS' admin section table and (2) it is in the user's
    /// <c>EnabledSections</c>. A user who has ever saved their own home settings only gets new
    /// sections when the admin row has "Allow User Override" switched off.
    /// </summary>
    public IReadOnlyList<SectionVisibility> GetVisibility(Guid userId, IEnumerable<string> sectionIds)
    {
        var result = new List<SectionVisibility>();
        if (_hss is null)
        {
            return result;
        }

        try
        {
            object? hssPlugin = _hss.GetType("Jellyfin.Plugin.HomeScreenSections.HomeScreenSectionsPlugin")?
                .GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?
                .GetValue(null);

            var rows = new Dictionary<string, (bool Enabled, bool AllowUserOverride)>(StringComparer.Ordinal);
            object? hssConfig = hssPlugin?.GetType().GetProperty("Configuration")?.GetValue(hssPlugin);
            if (hssConfig?.GetType().GetProperty("SectionSettings")?.GetValue(hssConfig) is System.Collections.IEnumerable settings)
            {
                foreach (object row in settings)
                {
                    Type t = row.GetType();
                    if (t.GetProperty("SectionId")?.GetValue(row) is string id)
                    {
                        rows[id] = (
                            t.GetProperty("Enabled")?.GetValue(row) as bool? ?? false,
                            t.GetProperty("AllowUserOverride")?.GetValue(row) as bool? ?? false);
                    }
                }
            }

            HashSet<string>? userEnabled = null;
            object? serviceProvider = hssPlugin?.GetType()
                .GetProperty("ServiceProvider", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?
                .GetValue(hssPlugin);
            Type? managerType = _hss.GetType("Jellyfin.Plugin.HomeScreenSections.Library.IHomeScreenManager");
            if (userId != Guid.Empty && serviceProvider is IServiceProvider sp && managerType is not null)
            {
                object? manager = sp.GetService(managerType);
                object? userSettings = managerType.GetMethod("GetUserSettings")?.Invoke(manager, new object[] { userId });
                if (userSettings?.GetType().GetProperty("EnabledSections")?.GetValue(userSettings) is IEnumerable<string> enabled)
                {
                    userEnabled = new HashSet<string>(enabled, StringComparer.Ordinal);
                }
            }

            foreach (string id in sectionIds)
            {
                bool inTable = rows.TryGetValue(id, out var row);
                result.Add(new SectionVisibility(
                    id,
                    inTable,
                    inTable && row.Enabled,
                    inTable && row.AllowUserOverride,
                    userEnabled?.Contains(id)));
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "HomeSectionsPlus: could not read HSS settings for the visibility check.");
        }

        return result;
    }

    /// <summary>
    /// HSS shows externally registered sections in its admin list under a generic label, because it
    /// looks titles up in its translation packs by section id. Adding our titles to the English pack
    /// (which HSS merges, and falls back to for every language) fixes that. Cosmetic, best effort.
    /// </summary>
    private void InjectSectionNames(Assembly hss, IReadOnlyDictionary<string, string> names)
    {
        if (names.Count == 0)
        {
            return;
        }

        try
        {
            object? hssPlugin = hss.GetType("Jellyfin.Plugin.HomeScreenSections.HomeScreenSectionsPlugin")?
                .GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?
                .GetValue(null);
            object? serviceProvider = hssPlugin?.GetType()
                .GetProperty("ServiceProvider", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?
                .GetValue(hssPlugin);
            Type? translationManagerType = hss.GetType("Jellyfin.Plugin.HomeScreenSections.Library.ITranslationManager");

            if (serviceProvider is not IServiceProvider sp || translationManagerType is null)
            {
                return;
            }

            object? translationManager = sp.GetService(translationManagerType);
            MethodInfo? update = translationManagerType.GetMethod("UpdateTranslationPack");
            MethodInfo? jParse = update?.GetParameters()[1].ParameterType
                .GetMethod("Parse", BindingFlags.Public | BindingFlags.Static, new[] { typeof(string) });

            if (translationManager is null || update is null || jParse is null)
            {
                return;
            }

            object pack = jParse.Invoke(null, new object[] { JsonSerializer.Serialize(names) })!;
            update.Invoke(translationManager, new[] { "en", pack });
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "HomeSectionsPlus: could not add section names to HSS translations (cosmetic only).");
        }
    }
}
