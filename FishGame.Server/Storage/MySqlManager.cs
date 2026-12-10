using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using FishGame.Protocol;
using MySqlConnector;

namespace FishGame.Storage
{
    public class UserRecord
    {
        public int Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string Nickname { get; set; } = string.Empty;
        public int TotalGames { get; set; }
        public int TotalWins { get; set; }
        public int TotalKills { get; set; }
        public int TotalDeaths { get; set; }
        public int HighestScore { get; set; }
    }

    public class PlayerMatchEntry
    {
        public int UserId { get; set; } // DB users.id (게스트인 경우 <= 0)
        public int SessionPlayerId { get; set; }
        public string Nickname { get; set; } = string.Empty;
        public int Kills { get; set; }
        public int Deaths { get; set; }
        public int ItemsEaten { get; set; }
        public int FinalScore { get; set; }
        public int MaxScore { get; set; }
        public int RankInRoom { get; set; }
        public bool IsWinner { get; set; }
        public string Status { get; set; } = "Normal"; // Normal, Surrendered, OpponentLeft, Aborted
    }

    public class MatchSaveData
    {
        public string MatchId { get; set; } = Guid.NewGuid().ToString("N");
        public int RoomId { get; set; }
        public DateTime StartedAt { get; set; }
        public DateTime EndedAt { get; set; }
        public List<PlayerMatchEntry> Players { get; set; } = new();
        public List<MatchEventItem> Events { get; set; } = new();
    }

    public class MatchEventItem
    {
        public double ElapsedSeconds { get; set; }
        public string EventType { get; set; } = string.Empty; // pickup, kill, respawn
        public string Actor { get; set; } = string.Empty;
        public string? Target { get; set; }
        public int? ScoreValue { get; set; }
        public int? CurrentScore { get; set; }
    }

    /// <summary>
    /// MySQL RDBMS 관리자
    /// (회원가입, 로그인 인증, 트랜잭션 기반 전적 배치 저장)
    /// </summary>
    public static class MySqlManager
    {
        public static bool IsAvailable { get; private set; }

        public static async Task<MySqlConnection> OpenAsync()
        {
            var conn = new MySqlConnection(DbConfig.MySqlConnectionString);
            await conn.OpenAsync();
            return conn;
        }

        public static async Task<bool> CheckAsync()
        {
            if (!DbConfig.IsLoaded)
            {
                DbConfig.LoadSettings();
            }

            try
            {
                await using var conn = await OpenAsync();
                await using var cmd = new MySqlCommand("SELECT VERSION();", conn);
                var version = await cmd.ExecuteScalarAsync();

                // 마이그레이션: match_records에 match_status 컬럼이 없으면 자동 추가
                try
                {
                    string alterSql = @"
                        SELECT COUNT(1) FROM information_schema.COLUMNS 
                        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'match_records' AND COLUMN_NAME = 'match_status';";
                    await using var cmdCol = new MySqlCommand(alterSql, conn);
                    long colCount = Convert.ToInt64(await cmdCol.ExecuteScalarAsync());
                    if (colCount == 0)
                    {
                        await using var cmdAlter = new MySqlCommand("ALTER TABLE match_records ADD COLUMN match_status VARCHAR(20) DEFAULT 'Normal';", conn);
                        await cmdAlter.ExecuteNonQueryAsync();
                    }
                }
                catch { }

                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"[MySQL] 연결 성공 — Version: {version}");
                Console.ResetColor();
                IsAvailable = true;
                return true;
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"[MySQL] 연결 실패 ({ex.Message}) — MySQL 없이 게스트/인메모리 모드로 구동됩니다.");
                Console.ResetColor();
                IsAvailable = false;
                return false;
            }
        }

        public static string HashPassword(string password)
        {
            byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(password));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        public static async Task<(bool Success, int UserId, string Message)> RegisterUserAsync(string username, string password, string nickname)
        {
            if (!IsAvailable)
            {
                return (false, 0, "MySQL 데이터베이스가 비활성화 상태입니다.");
            }

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(nickname))
            {
                return (false, 0, "아이디, 비밀번호, 닉네임을 모두 입력해주세요.");
            }

            try
            {
                await using var conn = await OpenAsync();

                // 1. 아이디 중복 체크
                await using var checkCmd = new MySqlCommand("SELECT COUNT(1) FROM users WHERE username = @username;", conn);
                checkCmd.Parameters.AddWithValue("@username", username);
                long count = Convert.ToInt64(await checkCmd.ExecuteScalarAsync());
                if (count > 0)
                {
                    return (false, 0, "이미 사용 중인 아이디입니다.");
                }

                // 2. 닉네임 중복 체크
                await using var nickCmd = new MySqlCommand("SELECT COUNT(1) FROM users WHERE nickname = @nickname;", conn);
                nickCmd.Parameters.AddWithValue("@nickname", nickname);
                long nickCount = Convert.ToInt64(await nickCmd.ExecuteScalarAsync());
                if (nickCount > 0)
                {
                    return (false, 0, "이미 사용 중인 닉네임입니다.");
                }

                // 3. 사용자 등록
                string hash = HashPassword(password);
                string insertSql = "INSERT INTO users (username, password_hash, nickname) VALUES (@username, @hash, @nickname);";
                await using var insertCmd = new MySqlCommand(insertSql, conn);
                insertCmd.Parameters.AddWithValue("@username", username);
                insertCmd.Parameters.AddWithValue("@hash", hash);
                insertCmd.Parameters.AddWithValue("@nickname", nickname);

                await insertCmd.ExecuteNonQueryAsync();
                int newUserId = (int)insertCmd.LastInsertedId;

                return (true, newUserId, "회원가입에 성공했습니다.");
            }
            catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
            {
                return (false, 0, "이미 존재하는 아이디 또는 닉네임입니다.");
            }
            catch (Exception ex)
            {
                return (false, 0, $"회원가입 에러: {ex.Message}");
            }
        }

        public static async Task<(bool Success, UserRecord? User, string Message)> AuthenticateUserAsync(string username, string password)
        {
            if (!IsAvailable)
            {
                return (false, null, "MySQL 데이터베이스가 비활성화 상태입니다.");
            }

            try
            {
                await using var conn = await OpenAsync();
                string sql = "SELECT id, username, password_hash, nickname, total_games, total_wins, total_kills, total_deaths, highest_score FROM users WHERE username = @username;";
                await using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@username", username);

                await using var reader = await cmd.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                {
                    return (false, null, "존재하지 않는 아이디입니다.");
                }

                string dbHash = reader.GetString("password_hash");
                string inputHash = HashPassword(password);

                if (!string.Equals(dbHash, inputHash, StringComparison.OrdinalIgnoreCase))
                {
                    return (false, null, "비밀번호가 일치하지 않습니다.");
                }

                var user = new UserRecord
                {
                    Id = reader.GetInt32("id"),
                    Username = reader.GetString("username"),
                    Nickname = reader.GetString("nickname"),
                    TotalGames = reader.GetInt32("total_games"),
                    TotalWins = reader.GetInt32("total_wins"),
                    TotalKills = reader.GetInt32("total_kills"),
                    TotalDeaths = reader.GetInt32("total_deaths"),
                    HighestScore = reader.GetInt32("highest_score")
                };

                return (true, user, "로그인 성공");
            }
            catch (Exception ex)
            {
                return (false, null, $"로그인 에러: {ex.Message}");
            }
        }

        public static async Task<(bool Available, string Message)> CheckNicknameAsync(string nickname)
        {
            if (!IsAvailable)
            {
                return (true, "사용 가능 (DB 비활성 상태)");
            }

            try
            {
                await using var conn = await OpenAsync();
                await using var cmd = new MySqlCommand("SELECT COUNT(1) FROM users WHERE nickname = @nickname;", conn);
                cmd.Parameters.AddWithValue("@nickname", nickname);
                long count = Convert.ToInt64(await cmd.ExecuteScalarAsync());

                if (count > 0)
                {
                    return (false, "이미 사용 중인 닉네임입니다.");
                }

                return (true, "사용 가능한 닉네임입니다.");
            }
            catch (Exception ex)
            {
                return (false, $"중복 체크 에러: {ex.Message}");
            }
        }

        /// <summary>
        /// 게임 종료 시 매치 전적 저장 (트랜잭션 기반)
        /// 1) match_records 테이블에 각 플레이어 기록 저장
        /// 2) users 테이블에 누적 킬, 데스, 승리, 최고점수 갱신
        /// </summary>
        public static async Task<bool> SaveMatchRecordsAsync(MatchSaveData data)
        {
            if (!IsAvailable) return false;

            try
            {
                await using var conn = await OpenAsync();
                await using var tx = await conn.BeginTransactionAsync();

                try
                {
                    foreach (var p in data.Players)
                    {
                        if (p.UserId <= 0) continue; // 비회원/게스트는 스킵

                        // 1. match_records 레코드 삽입
                        string matchSql = @"
                            INSERT INTO match_records (match_id, user_id, kills, deaths, items_eaten, final_score, max_score, rank_in_room, match_status)
                            VALUES (@matchId, @userId, @kills, @deaths, @itemsEaten, @finalScore, @maxScore, @rank, @matchStatus);";

                        await using var cmdMatch = new MySqlCommand(matchSql, conn, tx);
                        cmdMatch.Parameters.AddWithValue("@matchId", data.MatchId);
                        cmdMatch.Parameters.AddWithValue("@userId", p.UserId);
                        cmdMatch.Parameters.AddWithValue("@kills", p.Kills);
                        cmdMatch.Parameters.AddWithValue("@deaths", p.Deaths);
                        cmdMatch.Parameters.AddWithValue("@itemsEaten", p.ItemsEaten);
                        cmdMatch.Parameters.AddWithValue("@finalScore", p.FinalScore);
                        cmdMatch.Parameters.AddWithValue("@maxScore", p.MaxScore);
                        cmdMatch.Parameters.AddWithValue("@rank", p.RankInRoom);
                        cmdMatch.Parameters.AddWithValue("@matchStatus", p.Status);
                        await cmdMatch.ExecuteNonQueryAsync();

                        // 2. users 테이블 누적 통계 갱신
                        string userUpdateSql = @"
                            UPDATE users
                            SET total_games = total_games + 1,
                                total_wins = total_wins + @isWin,
                                total_kills = total_kills + @k,
                                total_deaths = total_deaths + @d,
                                highest_score = GREATEST(highest_score, @maxScore)
                            WHERE id = @userId;";

                        await using var cmdUser = new MySqlCommand(userUpdateSql, conn, tx);
                        cmdUser.Parameters.AddWithValue("@isWin", p.IsWinner ? 1 : 0);
                        cmdUser.Parameters.AddWithValue("@k", p.Kills);
                        cmdUser.Parameters.AddWithValue("@d", p.Deaths);
                        cmdUser.Parameters.AddWithValue("@maxScore", p.MaxScore);
                        cmdUser.Parameters.AddWithValue("@userId", p.UserId);
                        await cmdUser.ExecuteNonQueryAsync();
                    }

                    await tx.CommitAsync();
                    return true;
                }
                catch
                {
                    await tx.RollbackAsync();
                    throw;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[MySQL 전적 저장 에러] {ex.Message}");
                return false;
            }
        }

        public static async Task<List<TcpPacket.GameHistory>> GetUserHistoryAsync(int userId, int limit = 20)
        {
            var list = new List<TcpPacket.GameHistory>();
            if (!IsAvailable || userId <= 0) return list;

            try
            {
                await using var conn = await OpenAsync();
                string sql = @"
                    SELECT match_id, kills, deaths, items_eaten, final_score, max_score, rank_in_room, 
                           COALESCE(match_status, 'Normal') AS match_status, played_at
                    FROM match_records
                    WHERE user_id = @userId
                    ORDER BY played_at DESC
                    LIMIT @limit;";

                await using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@userId", userId);
                cmd.Parameters.AddWithValue("@limit", limit);

                await using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    string status = "Normal";
                    try { status = reader.GetString("match_status"); } catch { }

                    list.Add(new TcpPacket.GameHistory
                    {
                        MatchId = reader.GetString("match_id"),
                        Kills = reader.GetInt32("kills"),
                        Deaths = reader.GetInt32("deaths"),
                        ItemsEaten = reader.GetInt32("items_eaten"),
                        FinalScore = reader.GetInt32("final_score"),
                        MaxScore = reader.GetInt32("max_score"),
                        RankInRoom = reader.GetInt32("rank_in_room"),
                        Status = status,
                        PlayedAt = reader.GetDateTime("played_at")
                    });
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[MySQL 전적 조회 에러] {ex.Message}");
            }

            return list;
        }
    }
}
