namespace UniversalBackupTool.Tests.Commons
{
    /// <summary>
    /// A clock the test sets and moves. Local time is UTC, so archive names do not depend on the machine's time zone.
    /// </summary>
    internal class ManualTimeProvider : TimeProvider
    {
        public ManualTimeProvider(DateTimeOffset now)
        {
            this.Now = now;
        }

        public DateTimeOffset Now { get; set; }

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => this.Now.ToUniversalTime();

        public void Advance(TimeSpan time) => this.Now += time;
    }
}