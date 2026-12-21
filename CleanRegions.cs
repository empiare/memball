// The memory areas a clean can touch. Shared by the settings window, the right-click menu and the cleaner.
// The set mirrors Mem Reduct's areas; the defaults follow its default mask (the two areas that can
// slow the system down right after a clean -- full standby purge and modified page list -- start off).
using System;

sealed class CleanRegion
{
    public string Key;                  // language key, see Lang.T
    public Func<Settings, bool> Get;
    public Action<Settings, bool> Set;
}

static class CleanRegions
{
    public static readonly CleanRegion[] All =
    {
        new CleanRegion { Key = "region.workingSet",     Get = s => s.CleanWorkingSet,     Set = (s, v) => s.CleanWorkingSet = v },
        new CleanRegion { Key = "region.systemFileCache", Get = s => s.CleanSystemFileCache, Set = (s, v) => s.CleanSystemFileCache = v },
        new CleanRegion { Key = "region.modifiedList",   Get = s => s.CleanModifiedList,   Set = (s, v) => s.CleanModifiedList = v },
        new CleanRegion { Key = "region.standbyList",    Get = s => s.CleanStandbyList,    Set = (s, v) => s.CleanStandbyList = v },
        new CleanRegion { Key = "region.standbyLow",     Get = s => s.CleanStandbyPriority0, Set = (s, v) => s.CleanStandbyPriority0 = v },
        new CleanRegion { Key = "region.volumeCache",    Get = s => s.CleanVolumeCache,    Set = (s, v) => s.CleanVolumeCache = v },
        new CleanRegion { Key = "region.registryCache",  Get = s => s.CleanRegistryCache,  Set = (s, v) => s.CleanRegistryCache = v },
        new CleanRegion { Key = "region.combineLists",   Get = s => s.CleanCombineLists,   Set = (s, v) => s.CleanCombineLists = v },
    };
}
