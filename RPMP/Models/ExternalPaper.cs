using System;

namespace RPMP.Models
{
    public class ExternalPaper
    {
        public string ArxivId { get; set; }
        public string Title { get; set; }
        public string Authors { get; set; }
        public string Summary { get; set; }
        public DateTime? Published { get; set; }
        public string PrimaryCategory { get; set; }
        public string AbsUrl { get; set; }
        public string PdfUrl { get; set; }

        // Set when this arXiv paper is already saved in the portal.
        public int? LocalPaperId { get; set; }
    }
}