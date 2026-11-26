using Microsoft.Data.SqlClient;
using RPMP.Models;
using System;
using System.Collections.Generic;

namespace RPMP
{
    public class PaperRepository
    {
        private readonly DBHelper _dbHelper;

        public PaperRepository(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        // ---------- helpers that turn a database row into a ResearchPaper ----------

        private static bool HasColumn(SqlDataReader reader, string name)
        {
            for (int i = 0; i < reader.FieldCount; i++)
            {
                if (reader.GetName(i).Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string GetText(SqlDataReader reader, string name)
        {
            if (!HasColumn(reader, name))
            {
                return null;
            }

            object value = reader[name];
            return value == DBNull.Value ? null : value.ToString();
        }

        private static ResearchPaper MapPaper(SqlDataReader reader)
        {
            ResearchPaper paper = new ResearchPaper
            {
                PaperId = (int)reader["PaperId"],
                Title = reader["Title"].ToString(),
                Abstract = reader["Abstract"].ToString(),
                AuthorId = (int)reader["AuthorId"],
                CategoryId = (int)reader["CategoryId"],
                FilePath = reader["FilePath"].ToString(),
                UploadDate = (DateTime)reader["UploadDate"],
                Status = reader["Status"].ToString(),
                Remarks = GetText(reader, "Remarks"),
                CoAuthors = GetText(reader, "CoAuthors"),
                SourceUrl = GetText(reader, "SourceUrl"),
                ExternalAuthors = GetText(reader, "ExternalAuthors"),
                CategoryName = GetText(reader, "CategoryName"),
                AuthorName = GetText(reader, "AuthorName"),
                ReviewerName = GetText(reader, "ReviewerName")
            };

            if (HasColumn(reader, "ReviewedBy") && reader["ReviewedBy"] != DBNull.Value)
            {
                paper.ReviewedBy = (int)reader["ReviewedBy"];
            }

            if (HasColumn(reader, "ReviewDate") && reader["ReviewDate"] != DBNull.Value)
            {
                paper.ReviewDate = (DateTime)reader["ReviewDate"];
            }

            return paper;
        }

        // ---------- uploads and categories ----------

        public bool UploadPaper(ResearchPaper paper)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"INSERT INTO ResearchPapers (Title, Abstract, AuthorId, CategoryId, FilePath, Status, CoAuthors)
                                  VALUES (@Title, @Abstract, @AuthorId, @CategoryId, @FilePath, 'Pending', @CoAuthors)";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@Title", paper.Title);
                cmd.Parameters.AddWithValue("@Abstract", paper.Abstract);
                cmd.Parameters.AddWithValue("@AuthorId", paper.AuthorId);
                cmd.Parameters.AddWithValue("@CategoryId", paper.CategoryId);
                cmd.Parameters.AddWithValue("@FilePath", paper.FilePath);
                cmd.Parameters.AddWithValue("@CoAuthors", string.IsNullOrWhiteSpace(paper.CoAuthors) ? (object)DBNull.Value : paper.CoAuthors);

                conn.Open();
                int rowsAffected = cmd.ExecuteNonQuery();
                return rowsAffected > 0;
            }
        }

        public List<Category> GetAllCategories()
        {
            List<Category> categories = new List<Category>();

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = "SELECT * FROM Categories ORDER BY CategoryName";
                SqlCommand cmd = new SqlCommand(query, conn);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    categories.Add(new Category
                    {
                        CategoryId = (int)reader["CategoryId"],
                        CategoryName = reader["CategoryName"].ToString()
                    });
                }
            }

            return categories;
        }

        public bool AddCategory(string categoryName)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = "INSERT INTO Categories (CategoryName) VALUES (@CategoryName)";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@CategoryName", categoryName);

                conn.Open();
                int rowsAffected = cmd.ExecuteNonQuery();
                return rowsAffected > 0;
            }
        }

        public bool DeleteCategory(int categoryId)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = "DELETE FROM Categories WHERE CategoryId = @CategoryId";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@CategoryId", categoryId);

                conn.Open();
                int rowsAffected = cmd.ExecuteNonQuery();
                return rowsAffected > 0;
            }
        }

        // ---------- lists ----------

        public List<ResearchPaper> GetPapersByAuthor(int authorId)
        {
            List<ResearchPaper> papers = new List<ResearchPaper>();

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"SELECT p.*, c.CategoryName
                                  FROM ResearchPapers p
                                  JOIN Categories c ON p.CategoryId = c.CategoryId
                                  WHERE p.AuthorId = @AuthorId
                                  ORDER BY p.UploadDate DESC";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@AuthorId", authorId);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    papers.Add(MapPaper(reader));
                }
            }

            return papers;
        }

        public List<ResearchPaper> GetPendingPapers()
        {
            List<ResearchPaper> papers = new List<ResearchPaper>();

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"SELECT p.*, c.CategoryName, u.Name AS AuthorName
                                  FROM ResearchPapers p
                                  JOIN Categories c ON p.CategoryId = c.CategoryId
                                  JOIN Users u ON p.AuthorId = u.UserId
                                  WHERE p.Status = 'Pending'
                                  ORDER BY p.UploadDate ASC";
                SqlCommand cmd = new SqlCommand(query, conn);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    papers.Add(MapPaper(reader));
                }
            }

            return papers;
        }

        public int GetPendingCount()
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = "SELECT COUNT(*) FROM ResearchPapers WHERE Status = 'Pending'";
                SqlCommand cmd = new SqlCommand(query, conn);

                conn.Open();
                return (int)cmd.ExecuteScalar();
            }
        }

        public bool ReviewPaper(int paperId, string status, string remarks, int reviewerId)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"UPDATE ResearchPapers
                                  SET Status = @Status, Remarks = @Remarks, ReviewedBy = @ReviewedBy, ReviewDate = GETDATE()
                                  WHERE PaperId = @PaperId";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@Status", status);
                cmd.Parameters.AddWithValue("@Remarks", string.IsNullOrEmpty(remarks) ? (object)DBNull.Value : remarks);
                cmd.Parameters.AddWithValue("@ReviewedBy", reviewerId);
                cmd.Parameters.AddWithValue("@PaperId", paperId);

                conn.Open();
                int rowsAffected = cmd.ExecuteNonQuery();
                return rowsAffected > 0;
            }
        }

        public List<ResearchPaper> GetApprovedPapers(string searchTerm, int? categoryId)
        {
            List<ResearchPaper> papers = new List<ResearchPaper>();

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"SELECT p.*, c.CategoryName, u.Name AS AuthorName
                                  FROM ResearchPapers p
                                  JOIN Categories c ON p.CategoryId = c.CategoryId
                                  JOIN Users u ON p.AuthorId = u.UserId
                                  WHERE p.Status = 'Approved'
                                  AND (@SearchTerm IS NULL
                                       OR p.Title LIKE '%' + @SearchTerm + '%'
                                       OR u.Name LIKE '%' + @SearchTerm + '%'
                                       OR p.CoAuthors LIKE '%' + @SearchTerm + '%'
                                       OR p.ExternalAuthors LIKE '%' + @SearchTerm + '%')
                                  AND (@CategoryId IS NULL OR p.CategoryId = @CategoryId)
                                  ORDER BY p.UploadDate DESC";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@SearchTerm", string.IsNullOrEmpty(searchTerm) ? (object)DBNull.Value : searchTerm);
                cmd.Parameters.AddWithValue("@CategoryId", categoryId.HasValue ? (object)categoryId.Value : DBNull.Value);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    papers.Add(MapPaper(reader));
                }
            }

            return papers;
        }

        public List<ResearchPaper> GetRecentApprovedPapers(int count)
        {
            List<ResearchPaper> papers = new List<ResearchPaper>();

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"SELECT TOP (@Count) p.*, c.CategoryName, u.Name AS AuthorName
                                  FROM ResearchPapers p
                                  JOIN Categories c ON p.CategoryId = c.CategoryId
                                  JOIN Users u ON p.AuthorId = u.UserId
                                  WHERE p.Status = 'Approved'
                                  ORDER BY p.UploadDate DESC";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@Count", count);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    papers.Add(MapPaper(reader));
                }
            }

            return papers;
        }

        public ResearchPaper GetPaperById(int paperId)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"SELECT p.*, c.CategoryName, u.Name AS AuthorName, r.Name AS ReviewerName
                                  FROM ResearchPapers p
                                  JOIN Categories c ON p.CategoryId = c.CategoryId
                                  JOIN Users u ON p.AuthorId = u.UserId
                                  LEFT JOIN Users r ON p.ReviewedBy = r.UserId
                                  WHERE p.PaperId = @PaperId";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@PaperId", paperId);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                if (reader.Read())
                {
                    return MapPaper(reader);
                }

                return null;
            }
        }

        // ---------- papers imported from arXiv ----------

        public bool ExternalPaperExists(string sourceUrl)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = "SELECT COUNT(*) FROM ResearchPapers WHERE SourceUrl = @SourceUrl";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@SourceUrl", sourceUrl);

                conn.Open();
                return (int)cmd.ExecuteScalar() > 0;
            }
        }

        public bool ImportExternalPaper(ResearchPaper paper)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"INSERT INTO ResearchPapers
                                    (Title, Abstract, AuthorId, CategoryId, FilePath, Status, ReviewedBy, ReviewDate, Remarks, SourceUrl, ExternalAuthors)
                                  VALUES
                                    (@Title, @Abstract, @AuthorId, @CategoryId, @FilePath, 'Approved', @AuthorId, GETDATE(), 'Imported from arXiv', @SourceUrl, @ExternalAuthors)";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@Title", paper.Title);
                cmd.Parameters.AddWithValue("@Abstract", paper.Abstract);
                cmd.Parameters.AddWithValue("@AuthorId", paper.AuthorId);
                cmd.Parameters.AddWithValue("@CategoryId", paper.CategoryId);
                cmd.Parameters.AddWithValue("@FilePath", paper.FilePath);
                cmd.Parameters.AddWithValue("@SourceUrl", paper.SourceUrl);
                cmd.Parameters.AddWithValue("@ExternalAuthors", string.IsNullOrWhiteSpace(paper.ExternalAuthors) ? (object)DBNull.Value : paper.ExternalAuthors);

                conn.Open();
                int rowsAffected = cmd.ExecuteNonQuery();
                return rowsAffected > 0;
            }
        }

        // ---------- dashboard ----------

        public Dictionary<string, int> GetStats()
        {
            Dictionary<string, int> stats = new Dictionary<string, int>();

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"SELECT
                                  (SELECT COUNT(*) FROM ResearchPapers) AS Total,
                                  (SELECT COUNT(*) FROM ResearchPapers WHERE Status = 'Pending') AS Pending,
                                  (SELECT COUNT(*) FROM ResearchPapers WHERE Status = 'Approved') AS Approved,
                                  (SELECT COUNT(*) FROM ResearchPapers WHERE Status = 'Rejected') AS Rejected,
                                  (SELECT COUNT(*) FROM Users) AS TotalUsers";
                SqlCommand cmd = new SqlCommand(query, conn);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                if (reader.Read())
                {
                    stats["Total"] = (int)reader["Total"];
                    stats["Pending"] = (int)reader["Pending"];
                    stats["Approved"] = (int)reader["Approved"];
                    stats["Rejected"] = (int)reader["Rejected"];
                    stats["TotalUsers"] = (int)reader["TotalUsers"];
                }
            }

            return stats;
        }
    }
}