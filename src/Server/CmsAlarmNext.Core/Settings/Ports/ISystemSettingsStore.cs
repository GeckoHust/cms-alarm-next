using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Settings.Model;

namespace CmsAlarmNext.Core.Settings.Ports;

public interface ISystemSettingsStore : ICatalogStore<SystemSettingsState, SystemSettingsChanges, SystemSettingsProblem>;
