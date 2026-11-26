using Microsoft.Data.SqlClient;
using RPMP.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace RPMP
{
    // Views, ratings, bookmarks, similar papers and resubmission.
    public class EngagementRepository
    {
        private readonly DBHelper _dbHelper;

        public EngagementRepository(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        private static string Text(SqlDataReader reader, string name)
        {
            object value = reader[name];
            return value == DBNull.Value ? null : value.ToString();
        }

        private static ResearchPaper MapCard(SqlDataReader reader)
        {
            return new ResearchPaper
            {
                PaperId = (int)reader["PaperId"],
                Title = reader["Title"].ToString(),
                Abstract = reader["Abstract"].ToString(),
                AuthorId = (int)reader["AuthorId"],
                CategoryId = (int)reader["CategoryId"],
                FilePath = reader["FilePath"].ToString(),
                UploadDate = (DateTime)reader["UploadDate"],
                Status = reader["Status"].ToString(),
                CoAuthors = Text(reader, "CoAuthors"),
                SourceUrl = Text(reader, "SourceUrl"),
                ExternalAuthors = Text(reader, "ExternalAuthors"),
                ViewCount = (int)reader["ViewCount"],
                CategoryName = reader["CategoryName"].ToString(),
                AuthorName = reader["AuthorName"].ToString()
            };
        }

        // ---------- views ----------

        public void IncrementViews(int paperId)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                SqlCommand cmd = new SqlCommand("UPDATE ResearchPapers SET ViewCount = ViewCount + 1 WHERE PaperId = @PaperId", conn);
                cmd.Parameters.AddWithValue("@PaperId", paperId);

                conn.Open();
                cmd.ExecuteNonQuery();
            }
        }

        // Adds view count and rating numbers to a list of papers in one query.
        public void FillStats(List<ResearchPaper> papers)
        {
            if (papers == null || papers.Count == 0)
            {
                return;
            }

            // The ids are integers, so joining them is safe.
            string ids = string.Join(",", papers.Select(p => p.PaperId));

            Dictionary<int, (int Views, int Count, double Average)> stats = new Dictionary<int, (int Views, int Count, double Average)>();

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"SELECT p.PaperId, p.ViewCount,
                                        (SELECT COUNT(*) FROM Ratings r WHERE r.PaperId = p.PaperId) AS RatingCount,
                                        (SELECT AVG(CAST(r.Stars AS FLOAT)) FROM Ratings r WHERE r.PaperId = p.PaperId) AS AvgRating
                                 FROM ResearchPapers p
                                 WHERE p.PaperId IN (" + ids + ")";
                SqlCommand cmd = new SqlCommand(query, conn);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    double average = reader["AvgRating"] == DBNull.Value ? 0 : Convert.ToDouble(reader["AvgRating"]);
                    stats[(int)reader["PaperId"]] = ((int)reader["ViewCount"], (int)reader["RatingCount"], average);
                }
            }

            foreach (ResearchPaper paper in papers)
            {
                if (stats.TryGetValue(paper.PaperId, out var s))
                {
                    paper.ViewCount = s.Views;
                    paper.RatingCount = s.Count;
                    paper.AverageRating = s.Average;
                }
            }
        }

        public List<ResearchPaper> GetMostViewed(int count)
        {
            List<ResearchPaper> papers = new List<ResearchPaper>();

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"SELECT TOP (@Count) p.*, c.CategoryName, u.Name AS AuthorName
                                  FROM ResearchPapers p
                                  JOIN Categories c ON p.CategoryId = c.CategoryId
                                  JOIN Users u ON p.AuthorId = u.UserId
                                  WHERE p.Status = 'Approved' AND p.ViewCount > 0
                                  ORDER BY p.ViewCount DESC, p.UploadDate DESC";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@Count", count);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    papers.Add(MapCard(reader));
                }
            }

            FillStats(papers);
            return papers;
        }

        public List<ResearchPaper> GetSimilar(int categoryId, int excludePaperId, int count)
        {
            List<ResearchPaper> papers = new List<ResearchPaper>();

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"SELECT TOP (@Count) p.*, c.CategoryName, u.Name AS AuthorName
                                  FROM ResearchPapers p
                                  JOIN Categories c ON p.CategoryId = c.CategoryId
                                  JOIN Users u ON p.AuthorId = u.UserId
                                  WHERE p.Status = 'Approved'
                                    AND p.CategoryId = @CategoryId
                                    AND p.PaperId <> @ExcludeId
                                  ORDER BY p.ViewCount DESC, p.UploadDate DESC";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@Count", count);
                cmd.Parameters.AddWithValue("@CategoryId", categoryId);
                cmd.Parameters.AddWithValue("@ExcludeId", excludePaperId);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    papers.Add(MapCard(reader));
                }
            }

            FillStats(papers);
            return papers;
        }

        // ---------- ratings ----------

        // Returns 0 when the user has not rated this paper yet.
        public int GetUserRating(int paperId, int userId)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                SqlCommand cmd = new SqlCommand("SELECT Stars FROM Ratings WHERE PaperId = @PaperId AND UserId = @UserId", conn);
                cmd.Parameters.AddWithValue("@PaperId", paperId);
                cmd.Parameters.AddWithValue("@UserId", userId);

                conn.Open();
                object result = cmd.ExecuteScalar();
                return result == null ? 0 : Convert.ToInt32(result);
            }
        }

        // Adds the rating, or changes it if the user already rated this paper.
        public bool SaveRating(int paperId, int userId, int stars)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"IF EXISTS (SELECT 1 FROM Ratings WHERE PaperId = @PaperId AND UserId = @UserId)
                                     UPDATE Ratings SET Stars = @Stars, RatedDate = GETDATE() WHERE PaperId = @PaperId AND UserId = @UserId
                                 ELSE
                                     INSERT INTO Ratings (PaperId, UserId, Stars) VALUES (@PaperId, @UserId, @Stars)";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@PaperId", paperId);
                cmd.Parameters.AddWithValue("@UserId", userId);
                cmd.Parameters.AddWithValue("@Stars", stars);

                conn.Open();
                return cmd.ExecuteNonQuery() > 0;
            }
        }

        // ---------- reading list ----------

        public bool IsBookmarked(int userId, int paperId)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                SqlCommand cmd = new SqlCommand("SELECT COUNT(*) FROM Bookmarks WHERE UserId = @UserId AND PaperId = @PaperId", conn);
                cmd.Parameters.AddWithValue("@UserId", userId);
                cmd.Parameters.AddWithValue("@PaperId", paperId);

                conn.Open();
                return (int)cmd.ExecuteScalar() > 0;
            }
        }

        // Saves the paper if it is not saved, removes it if it is. Returns true when it is now saved.
        public bool ToggleBookmark(int userId, int paperId)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"IF EXISTS (SELECT 1 FROM Bookmarks WHERE UserId = @UserId AND PaperId = @PaperId)
                                 BEGIN
                                     DELETE FROM Bookmarks WHERE UserId = @UserId AND PaperId = @PaperId;
                                     SELECT 0;
                                 END
                                 ELSE
                                 BEGIN
                                     INSERT INTO Bookmarks (UserId, PaperId) VALUES (@UserId, @PaperId);
                                     SELECT 1;
                                 END";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@UserId", userId);
                cmd.Parameters.AddWithValue("@PaperId", paperId);

                conn.Open();
                return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
            }
        }

        public List<ResearchPaper> GetBookmarkedPapers(int userId)
        {
            List<ResearchPaper> papers = new List<ResearchPaper>();

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"SELECT p.*, c.CategoryName, u.Name AS AuthorName
                                  FROM Bookmarks b
                                  JOIN ResearchPapers p ON b.PaperId = p.PaperId
                                  JOIN Categories c ON p.CategoryId = c.CategoryId
                                  JOIN Users u ON p.AuthorId = u.UserId
                                  WHERE b.UserId = @UserId AND p.Status = 'Approved'
                                  ORDER BY b.SavedDate DESC";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@UserId", userId);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    papers.Add(MapCard(reader));
                }
            }

            FillStats(papers);
            return papers;
        }

        // ---------- revise and resubmit ----------

        // Only the author can resubmit, and only a Rejected paper. It goes back to Pending.
        public bool ResubmitPaper(ResearchPaper paper)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"UPDATE ResearchPapers
                                  SET Title = @Title, Abstract = @Abstract, CategoryId = @CategoryId,
                                      CoAuthors = @CoAuthors, FilePath = @FilePath,
                                      Status = 'Pending', ReviewedBy = NULL, ReviewDate = NULL, Remarks = NULL,
                                      AuthorNotified = 1, UploadDate = GETDATE()
                                  WHERE PaperId = @PaperId AND AuthorId = @AuthorId AND Status = 'Rejected'";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@Title", paper.Title);
                cmd.Parameters.AddWithValue("@Abstract", paper.Abstract);
                cmd.Parameters.AddWithValue("@CategoryId", paper.CategoryId);
                cmd.Parameters.AddWithValue("@CoAuthors", string.IsNullOrWhiteSpace(paper.CoAuthors) ? (object)DBNull.Value : paper.CoAuthors);
                cmd.Parameters.AddWithValue("@FilePath", paper.FilePath);
                cmd.Parameters.AddWithValue("@PaperId", paper.PaperId);
                cmd.Parameters.AddWithValue("@AuthorId", paper.AuthorId);

                conn.Open();
                return cmd.ExecuteNonQuery() > 0;
            }
        }
    }
}