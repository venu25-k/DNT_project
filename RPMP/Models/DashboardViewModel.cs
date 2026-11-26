using System.Collections.Generic;

namespace RPMP.Models
{
    public class ChartPoint
    {
        public string Label { get; set; }
        public int Value { get; set; }
        public int Value2 { get; set; }
    }

    public class DashboardViewModel
    {
        public Dictionary<string, int> Stats { get; set; }
        public List<ChartPoint> Categories { get; set; }
        public List<ChartPoint> Months { get; set; }
        public List<ChartPoint> Roles { get; set; }
        public List<ChartPoint> TopViewed { get; set; }
    }
}