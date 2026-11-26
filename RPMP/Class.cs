using Microsoft.Data.SqlClient;

namespace RPMP
{
    public class NotificationRepository
    {
        private readonly DBHelper _dbHelper;

        public NotificationRepository(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        // Called when Faculty reviews a paper, so the author gets a notification.
        public void MarkPaperUnseen(int paperId)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                SqlCommand cmd = new SqlCommand("UPDATE ResearchPapers SET AuthorNotified = 0 WHERE PaperId = @PaperId", conn);
                cmd.Parameters.AddWithValue("@PaperId", paperId);

                conn.Open();
                cmd.ExecuteNonQuery();
            }
        }

        public int GetUnseenCount(int authorId)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                SqlCommand cmd = new SqlCommand("SELECT COUNT(*) FROM ResearchPapers WHERE AuthorId = @AuthorId AND AuthorNotified = 0", conn);
                cmd.Parameters.AddWithValue("@AuthorId", authorId);

                conn.Open();
                return (int)cmd.ExecuteScalar();
            }
        }

        // Called when the student opens My Papers.
        public void MarkAllSeen(int authorId)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                SqlCommand cmd = new SqlCommand("UPDATE ResearchPapers SET AuthorNotified = 1 WHERE AuthorId = @AuthorId AND AuthorNotified = 0", conn);
                cmd.Parameters.AddWithValue("@AuthorId", authorId);

                conn.Open();
                cmd.ExecuteNonQuery();
            }
        }
    }
}