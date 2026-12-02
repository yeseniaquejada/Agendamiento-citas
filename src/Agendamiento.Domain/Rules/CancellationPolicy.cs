namespace Agendamiento.Domain.Rules;

public static class CancellationPolicy
{
    /// <summary>
    /// A customer may cancel or reschedule with the e-mail link only while
    /// <c>now &lt;= startsAt - noticeMinutes</c>. The panel is not limited by this policy.
    /// </summary>
    public static bool CustomerCanModify(DateTimeOffset startsAt, int noticeMinutes, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(noticeMinutes);
        return now <= startsAt.AddMinutes(-noticeMinutes);
    }
}
