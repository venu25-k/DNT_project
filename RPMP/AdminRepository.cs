using Microsoft.Data.SqlClient;
using RPMP.Models;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace RPMP
{
    public class AdminRepository
    {
        private readonly DBHelper _dbHelper;

        public AdminRepository(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public List<ResearchPaper> GetAllPapers()
        {
            List<ResearchPaper> papers = new List<ResearchPaper>();

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"SELECT p.PaperId, p.Title, p.Status, p.UploadDate, p.FilePath,
                                        p.SourceUrl, p.ExternalAuthors, p.CoAuthors,
                                        c.CategoryName, u.Name AS AuthorName
                                  FROM ResearchPapers p
                                  JOIN Categories c ON p.CategoryId = c.CategoryId
                                  JOIN Users u ON p.AuthorId = u.UserId
                                  ORDER BY p.UploadDate DESC";
                SqlCommand cmd = new SqlCommand(query, conn);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    papers.Add(new ResearchPaper
                    {
                        PaperId = (int)reader["PaperId"],
                        Title = reader["Title"].ToString(),
                        Status = reader["Status"].ToString(),
                        UploadDate = (DateTime)reader["UploadDate"],
                        FilePath = reader["FilePath"].ToString(),
                        SourceUrl = reader["SourceUrl"] == DBNull.Value ? null : reader["SourceUrl"].ToString(),
                        ExternalAuthors = reader["ExternalAuthors"] == DBNull.Value ? null : reader["ExternalAuthors"].ToString(),
                        CoAuthors = reader["CoAuthors"] == DBNull.Value ? null : reader["CoAuthors"].ToString(),
                        CategoryName = reader["CategoryName"].ToString(),
                        AuthorName = reader["AuthorName"].ToString()
                    });
                }
            }

            return papers;
        }

        // Deletes a paper and its comments together. Returns false if the paper does not exist.
        public bool DeletePaper(int paperId, out string filePath)
        {
            filePath = null;

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                conn.Open();

                using (SqlTransaction transaction = conn.BeginTransaction())
                {
                    try
                    {
                        SqlCommand getCmd = new SqlCommand("SELECT FilePath FROM ResearchPapers WHERE PaperId = @PaperId", conn, transaction);
                        getCmd.Parameters.AddWithValue("@PaperId", paperId);
                        object result = getCmd.ExecuteScalar();

                        if (result == null)
                        {
                            transaction.Rollback();
                            return false;
                        }

                        filePath = result.ToString();

                        SqlCommand commentsCmd = new SqlCommand("DELETE FROM Comments WHERE PaperId = @PaperId", conn, transaction);
                        commentsCmd.Parameters.AddWithValue("@PaperId", paperId);
                        commentsCmd.ExecuteNonQuery();

                        SqlCommand paperCmd = new SqlCommand("DELETE FROM ResearchPapers WHERE PaperId = @PaperId", conn, transaction);
                        paperCmd.Parameters.AddWithValue("@PaperId", paperId);
                        int rows = paperCmd.ExecuteNonQuery();

                        transaction.Commit();
                        return rows > 0;
                    }
                    catch
                    {
                        transaction.Rollback();
                        throw;
                    }
                }
            }
        }

        public bool DeleteComment(int commentId)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = "DELETE FROM Comments WHERE CommentId = @CommentId";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@CommentId", commentId);

                conn.Open();
                int rowsAffected = cmd.ExecuteNonQuery();
                return rowsAffected > 0;
            }
        }

        public bool IsCategoryInUse(int categoryId)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = "SELECT COUNT(*) FROM ResearchPapers WHERE CategoryId = @CategoryId";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@CategoryId", categoryId);

                conn.Open();
                return (int)cmd.ExecuteScalar() > 0;
            }
        }

        // ---------- data for the dashboard charts ----------

        // The 8 categories that have the most papers.
        public List<ChartPoint> GetPapersByCategory()
        {
            List<ChartPoint> points = new List<ChartPoint>();

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"SELECT TOP 8 c.CategoryName AS Label, COUNT(*) AS Total
                                  FROM ResearchPapers p
                                  JOIN Categories c ON p.CategoryId = c.CategoryId
                                  GROUP BY c.CategoryName
                                  ORDER BY COUNT(*) DESC";
                SqlCommand cmd = new SqlCommand(query, conn);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    points.Add(new ChartPoint
                    {
                        Label = reader["Label"].ToString(),
                        Value = (int)reader["Total"]
                    });
                }
            }

            return points;
        }

        // Papers added per month for the last N months. Value = student uploads, Value2 = opened from arXiv.
        public List<ChartPoint> GetMonthlyPapers(int months)
        {
            DateTime firstMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-(months - 1));
            Dictionary<string, (int Students, int Arxiv)> found = new Dictionary<string, (int Students, int Arxiv)>();

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"SELECT YEAR(UploadDate) AS Y, MONTH(UploadDate) AS M,
                                        SUM(CASE WHEN SourceUrl IS NULL THEN 1 ELSE 0 END) AS Students,
                                        SUM(CASE WHEN SourceUrl IS NOT NULL THEN 1 ELSE 0 END) AS Arxiv
                                  FROM ResearchPapers
                                  WHERE UploadDate >= @From
                                  GROUP BY YEAR(UploadDate), MONTH(UploadDate)";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@From", firstMonth);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    string key = (int)reader["Y"] + "-" + (int)reader["M"];
                    found[key] = ((int)reader["Students"], (int)reader["Arxiv"]);
                }
            }

            // Every month appears in the chart, even a month with no papers.
            List<ChartPoint> points = new List<ChartPoint>();

            for (int i = 0; i < months; i++)
            {
                DateTime month = firstMonth.AddMonths(i);
                found.TryGetValue(month.Year + "-" + month.Month, out var counts);

                points.Add(new ChartPoint
                {
                    Label = month.ToString("MMM yy", CultureInfo.InvariantCulture),
                    Value = counts.Students,
                    Value2 = counts.Arxiv
                });
            }

            return points;
        }
    }
}