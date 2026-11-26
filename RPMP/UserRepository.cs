using Microsoft.Data.SqlClient;
using RPMP.Models;
using System;
using System.Collections.Generic;

namespace RPMP
{
    public class UserRepository
    {
        private readonly DBHelper _dbHelper;

        public UserRepository(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public bool RegisterUser(User user)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = "INSERT INTO Users (Name, Email, PasswordHash, Role) VALUES (@Name, @Email, @PasswordHash, @Role)";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@Name", user.Name);
                cmd.Parameters.AddWithValue("@Email", user.Email);
                cmd.Parameters.AddWithValue("@PasswordHash", user.PasswordHash);
                cmd.Parameters.AddWithValue("@Role", user.Role);

                conn.Open();
                int rowsAffected = cmd.ExecuteNonQuery();
                return rowsAffected > 0;
            }
        }

        public User GetUserByEmail(string email)
        {
            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = "SELECT * FROM Users WHERE Email = @Email";
                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@Email", email);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                if (reader.Read())
                {
                    return new User
                    {
                        UserId = (int)reader["UserId"],
                        Name = reader["Name"].ToString(),
                        Email = reader["Email"].ToString(),
                        PasswordHash = reader["PasswordHash"].ToString(),
                        Role = reader["Role"].ToString(),
                        CreatedDate = (DateTime)reader["CreatedDate"]
                    };
                }
                return null;
            }
        }

        public List<User> GetAllUsers()
        {
            List<User> users = new List<User>();

            using (SqlConnection conn = _dbHelper.GetConnection())
            {
                string query = "SELECT * FROM Users ORDER BY Name";
                SqlCommand cmd = new SqlCommand(query, conn);

                conn.Open();
                SqlDataReader reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    users.Add(new User
                    {
                        UserId = (int)reader["UserId"],
                        Name = reader["Name"].ToString(),
                        Email = reader["Email"].ToString(),
                        Role = reader["Role"].ToString(),
                        CreatedDate = (DateTime)reader["CreatedDate"]
                    });
                }
            }

            return users;
        }
    }
}