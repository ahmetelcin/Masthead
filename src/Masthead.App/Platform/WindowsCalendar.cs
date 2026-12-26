using System.Runtime.InteropServices;
using Masthead.Core.Calendar;
using Masthead.Core.Languages;
using Windows.ApplicationModel.Appointments;

namespace Masthead.App.Platform;

/// <summary>Windows'ta kayıtlı takvimler (ör. Outlook hesabı). Yalnızca okur.</summary>
internal sealed class WindowsCalendar
{
    private AppointmentStore? _store;

    /// <returns>Windows izin vermiyorsa boş.</returns>
    public async Task<IReadOnlyList<CalendarEvent>> ReadAsync(DateTimeOffset from, DateTimeOffset to)
    {
        try
        {
            _store ??= await AppointmentManager.RequestStoreAsync(AppointmentStoreAccessType.AllCalendarsReadOnly).OnPool();
            if (_store is null)
                return [];
            var options = new FindAppointmentsOptions();
            foreach (string property in new[] { AppointmentProperties.Subject, AppointmentProperties.Location, AppointmentProperties.StartTime,
                AppointmentProperties.Duration, AppointmentProperties.AllDay, AppointmentProperties.IsCanceledMeeting })
                options.FetchProperties.Add(property);
            var found = await _store.FindAppointmentsAsync(from, to - from, options).OnPool();
            return [.. found.Where(a => !a.IsCanceledMeeting).Select(a => new CalendarEvent($"{a.LocalId}@{a.StartTime.UtcTicks}",
                string.IsNullOrWhiteSpace(a.Subject) ? Texts.Get("calendar.untitled") : a.Subject.Trim(), a.StartTime, a.StartTime + a.Duration, a.AllDay,
                string.IsNullOrWhiteSpace(a.Location) ? null : a.Location.Trim()))];
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or TimeoutException or InvalidOperationException)
        {
            _store = null;
            return [];
        }
    }
}
