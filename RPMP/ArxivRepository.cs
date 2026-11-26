using Microsoft.Data.SqlClient;

namespace RPMP
{
    public class ArxivRepository
    {
        private readonly DBHelper _dbHelper;

        public ArxivRepository(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        // Finds which of these arXiv links are already saved in the portal, in one query.
        public Dictionary<string, int> GetPaperIdsBySourceUrls(List<string> urls)
        {
            Dictionary<string, int> result = new Dictionary<string, int>();

            if (urls == null || urls.Count == 0)
            {
                return result;
            }

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                SqlCommand cmd = new SqlCommand();
                cmd.Connection = conn;

                List<string> names = new List<string>();
                for (int i = 0; i < urls.Count; i++)
                {
                    string name = "@u" + i;
                    names.Add(name);
                    cmd.Parameters.AddWithValue(name, urls[i]);
                }

                cmd.CommandText = "SELECT PaperId, SourceUrl FROM ResearchPapers WHERE SourceUrl IN (" + string.Join(",", names) + ")";

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    result[reader["SourceUrl"].ToString()] = (int)reader["PaperId"];
                }
            }

            return result;
        }
    }
}