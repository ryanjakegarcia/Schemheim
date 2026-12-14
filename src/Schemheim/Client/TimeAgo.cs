using System;

namespace PlanBuild.Client
{
    // Rough age for list rows, e.g. "5 min ago" or "3 days ago".
    internal static class TimeAgo
    {
        public static string Describe(TimeSpan age)
        {
            if (age < TimeSpan.FromMinutes(1)) return "just now";
            if (age < TimeSpan.FromHours(1)) return $"{(int)age.TotalMinutes} min ago";
            if (age < TimeSpan.FromHours(48)) return $"{(int)age.TotalHours} h ago";
            int days = (int)age.TotalDays;
            return days == 1 ? "1 day ago" : $"{days} days ago";
        }
    }
}
