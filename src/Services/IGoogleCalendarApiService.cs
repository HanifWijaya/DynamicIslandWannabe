using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public interface IGoogleCalendarApiService
    {
        /// <summary>
        /// Last error message from Google Calendar API, if any.
        /// </summary>
        string? LastApiError { get; }

        /// <summary>
        /// Pushes a new ScheduleItem to Google Calendar.
        /// Returns the newly created Google Event ID if successful, or null on failure.
        /// </summary>
        Task<string?> PushEventAsync(ScheduleItem item, CancellationToken cancellationToken = default);

        /// <summary>
        /// Updates an existing event on Google Calendar matching item.GoogleEventId.
        /// </summary>
        Task<bool> UpdateEventAsync(ScheduleItem item, CancellationToken cancellationToken = default);

        /// <summary>
        /// Deletes an event from Google Calendar matching the given Google Event ID.
        /// </summary>
        Task<bool> DeleteEventAsync(string googleEventId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Fetches events from Google Calendar between the specified dates for two-way synchronization.
        /// </summary>
        Task<List<ScheduleItem>> FetchUpcomingEventsAsync(DateTime timeMin, DateTime timeMax, CancellationToken cancellationToken = default);
    }
}
