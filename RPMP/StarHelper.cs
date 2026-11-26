using System;

namespace RPMP
{
    public static class StarHelper
    {
        // Turns 3.6 into ★★★★☆
        public static string Render(double average)
        {
            int filled = (int)Math.Round(average, MidpointRounding.AwayFromZero);

            if (filled < 0)
            {
                filled = 0;
            }

            if (filled > 5)
            {
                filled = 5;
            }

            return new string('★', filled) + new string('☆', 5 - filled);
        }
    }
}