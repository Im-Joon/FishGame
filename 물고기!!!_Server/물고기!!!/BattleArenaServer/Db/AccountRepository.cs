using System;
using System.Security.Cryptography;
using System.Threading.Tasks;
using MySqlConnector;

namespace BattleArenaServer
{
    internal static class AccountRepository
    {
        private const int Iterations = 600_000;
        private const int KeyLength = 32;
        private static readonly byte[] DummySalt = RandomNumberGenerator.GetBytes(16);

        internal static bool IsValidLoginId(string value)
        {
            if (value.Length is < 3 or > 32)
                return false;

            foreach (char c in value)
            {
                if (c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_'))
                    return false;
            }
            return true;
        }

        internal static bool IsValidPassword(string value) => value.Length is >= 8 and <= 128;

        internal static async Task RegisterAsync(string loginId, string nickname, string password)
        {
            byte[] salt = RandomNumberGenerator.GetBytes(16);
            byte[] hash = HashPassword(password, salt, Iterations);
            await using MySqlConnection connection = await Db.OpenAsync();
            await using MySqlTransaction transaction = await connection.BeginTransactionAsync();

            await using var player = new MySqlCommand("INSERT INTO players (nickname) VALUES (@nickname)",
                connection, transaction);
            player.Parameters.AddWithValue("@nickname", nickname);
            await player.ExecuteNonQueryAsync();

            await using var credentials = new MySqlCommand(
                "INSERT INTO player_credentials (player_id, login_id, password_salt, password_hash, password_iterations) " +
                "VALUES (@id, @login, @salt, @hash, @iterations)", connection, transaction);
            credentials.Parameters.AddWithValue("@id", player.LastInsertedId);
            credentials.Parameters.AddWithValue("@login", loginId);
            credentials.Parameters.AddWithValue("@salt", salt);
            credentials.Parameters.AddWithValue("@hash", hash);
            credentials.Parameters.AddWithValue("@iterations", Iterations);
            await credentials.ExecuteNonQueryAsync();

            await transaction.CommitAsync();
        }

        internal static async Task<PlayerRecord?> AuthenticateAsync(string loginId, string password)
        {
            PlayerRecord? player = null;
            byte[] salt = DummySalt;
            byte[] expected = Array.Empty<byte>();
            int iterations = Iterations;

            await using (MySqlConnection connection = await Db.OpenAsync())
            {
                await using var command = new MySqlCommand(
                    "SELECT p.id, p.nickname, p.best_score, p.games_played, " +
                    "c.password_salt, c.password_hash, c.password_iterations " +
                    "FROM player_credentials c JOIN players p ON p.id = c.player_id WHERE c.login_id = @login", connection);
                command.Parameters.AddWithValue("@login", loginId);
                await using MySqlDataReader reader = await command.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    player = new PlayerRecord
                    {
                        Id = reader.GetInt32(0),
                        Nickname = reader.GetString(1),
                        BestScore = reader.GetInt32(2),
                        GamesPlayed = reader.GetInt32(3)
                    };
                    salt = reader.GetFieldValue<byte[]>(4);
                    expected = reader.GetFieldValue<byte[]>(5);
                    iterations = reader.GetInt32(6);
                }
            }

            return VerifyPassword(password, salt, expected, iterations) ? player : null;
        }

        private static byte[] HashPassword(string password, byte[] salt, int iterations) =>
            Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, KeyLength);

        private static bool VerifyPassword(string password, byte[] salt, byte[] expected, int iterations)
        {
            if (iterations is <= 0 or > 2_000_000 || salt.Length != 16)
                return false;

            byte[] actual = HashPassword(password, salt, iterations);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
    }
}
