using System;

namespace RPMP.Models
{
    public class Comment
    {
        public int CommentId { get; set; }
        public int PaperId { get; set; }
        public string CommenterName { get; set; }
        public string CommentText { get; set; }
        public DateTime CommentDate { get; set; }
    }
}