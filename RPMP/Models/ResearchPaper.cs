using System;

namespace RPMP.Models
{
    public class ResearchPaper
    {
        public int PaperId { get; set; }
        public string Title { get; set; }
        public string Abstract { get; set; }
        public int AuthorId { get; set; }
        public int CategoryId { get; set; }
        public string FilePath { get; set; }
        public DateTime UploadDate { get; set; }
        public string Status { get; set; }
        public int? ReviewedBy { get; set; }
        public DateTime? ReviewDate { get; set; }
        public string Remarks { get; set; }
        public string CoAuthors { get; set; }
        public string SourceUrl { get; set; }
        public string ExternalAuthors { get; set; }

        public string AuthorName { get; set; }
        public string CategoryName { get; set; }
        public string ReviewerName { get; set; }

        // Filled in by EngagementRepository
        public int ViewCount { get; set; }
        public double AverageRating { get; set; }
        public int RatingCount { get; set; }

        public bool IsExternal
        {
            get { return !string.IsNullOrWhiteSpace(SourceUrl); }
        }

        public string DisplayAuthors
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(ExternalAuthors))
                {
                    return ExternalAuthors;
                }

                return string.IsNullOrWhiteSpace(CoAuthors)
                    ? AuthorName
                    : AuthorName + ", " + CoAuthors;
            }
        }
    }
}