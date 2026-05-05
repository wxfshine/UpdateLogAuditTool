namespace UpdateLogAuditTool.Modules.Support;

internal static class CycleWindowHelper
{
    public static (DateTime Start, DateTime End) GetCycleRange(DateTime referenceTime, int startDay, int endDay)
    {
        startDay = Math.Clamp(startDay, 1, 28);
        endDay = Math.Clamp(endDay, 1, 28);

        if (startDay <= endDay)
        {
            var start = new DateTime(referenceTime.Year, referenceTime.Month, startDay, 0, 0, 0, DateTimeKind.Local);
            var end = new DateTime(referenceTime.Year, referenceTime.Month, endDay, 23, 59, 59, DateTimeKind.Local);

            if (referenceTime < start)
            {
                start = start.AddMonths(-1);
                end = new DateTime(start.Year, start.Month, endDay, 23, 59, 59, DateTimeKind.Local);
            }

            return (start, end);
        }

        if (referenceTime.Day >= startDay)
        {
            var start = new DateTime(referenceTime.Year, referenceTime.Month, startDay, 0, 0, 0, DateTimeKind.Local);
            var nextMonth = start.AddMonths(1);
            var end = new DateTime(nextMonth.Year, nextMonth.Month, endDay, 23, 59, 59, DateTimeKind.Local);
            return (start, end);
        }

        if (referenceTime.Day <= endDay)
        {
            var end = new DateTime(referenceTime.Year, referenceTime.Month, endDay, 23, 59, 59, DateTimeKind.Local);
            var previousMonth = end.AddMonths(-1);
            var start = new DateTime(previousMonth.Year, previousMonth.Month, startDay, 0, 0, 0, DateTimeKind.Local);
            return (start, end);
        }

        {
            var end = new DateTime(referenceTime.Year, referenceTime.Month, endDay, 23, 59, 59, DateTimeKind.Local);
            var previousMonth = end.AddMonths(-1);
            var start = new DateTime(previousMonth.Year, previousMonth.Month, startDay, 0, 0, 0, DateTimeKind.Local);
            return (start, end);
        }
    }
}
