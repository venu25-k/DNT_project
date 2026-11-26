using Microsoft.Data.SqlClient;
using RPMP.Models;
using System;
using System.Collections.Generic;

namespace RPMP
{
    public class CommentRepository
    {
        private readonly DBHelper _dbHelper;

        public CommentRepository(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public bool AddComment(Comment comment)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"INSERT INTO Comments (PaperId, CommenterName, CommentText)
                                  VALUES (@PaperId, @CommenterName, @CommentText)";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@PaperId", comment.PaperId);
                cmd.Parameters.AddWithValue("@CommenterName", comment.CommenterName);
                cmd.Parameters.AddWithValue("@CommentText", comment.CommentText);

                conn.Open();
                int rowsAffected = cmd.ExecuteNonQuery();
                return rowsAffected > 0;
            }
        }

        public List<Comment> GetCommentsByPaper(int paperId)
        {
            List<Comment> comments = new List<Comment>();

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = @"SELECT * FROM Comments
                                  WHERE PaperId = @PaperId
                                  ORDER BY CommentDate DESC";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@PaperId", paperId);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    comments.Add(new Comment
                    {
                        CommentId = (int)reader["CommentId"],
                        PaperId = (int)reader["PaperId"],
                        CommenterName = reader["CommenterName"].ToString(),
                        CommentText = reader["CommentText"].ToString(),
                        CommentDate = (DateTime)reader["CommentDate"]
                    });
                }
            }

            return comments;
        }
    }
}