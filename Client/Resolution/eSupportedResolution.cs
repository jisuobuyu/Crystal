using System;
using System.Drawing;

namespace Client.Resolution
{
    public enum eSupportedResolution
    {
        w1024h768 = 1024,
        w1280h800 = 1280,
        w1366h768 = 1366,
        w1920h1080 = 1920,
        w2560h1440 = 2560
    }

    public static class SupportedResolution
    {
        public static eSupportedResolution Normalize(int resolution)
        {
            if (Enum.IsDefined(typeof(eSupportedResolution), resolution))
                return (eSupportedResolution)resolution;

            return eSupportedResolution.w1024h768;
        }

        public static Size GetSize(int resolution)
        {
            return GetSize(Normalize(resolution));
        }

        public static Size GetSize(eSupportedResolution resolution)
        {
            switch (resolution)
            {
                case eSupportedResolution.w1280h800:
                    return new Size(1280, 800);
                case eSupportedResolution.w1366h768:
                    return new Size(1366, 768);
                case eSupportedResolution.w1920h1080:
                    return new Size(1920, 1080);
                case eSupportedResolution.w2560h1440:
                    return new Size(2560, 1440);
                default:
                    return new Size(1024, 768);
            }
        }

        public static eSupportedResolution GetNext(int current, bool fullscreenOnly)
        {
            var values = (eSupportedResolution[])Enum.GetValues(typeof(eSupportedResolution));
            int start = Array.IndexOf(values, Normalize(current));

            for (int i = 1; i <= values.Length; i++)
            {
                eSupportedResolution next = values[(start + i) % values.Length];

                if (!fullscreenOnly
                    || DisplayResolutions.DisplaySupportedResolutions.Count == 0
                    || DisplayResolutions.DisplaySupportedResolutions.Contains(next))
                {
                    return next;
                }
            }

            return Normalize(current);
        }
    }
}
