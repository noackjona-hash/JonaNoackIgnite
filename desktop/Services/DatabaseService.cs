using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Ignite.Desktop.Models;
using Microsoft.Data.Sqlite;

namespace Ignite.Desktop.Services
{
    public class AuditEntry
    {
        public int Id { get; set; }
        public DateTime Timestamp { get; set; }
        public string Action { get; set; } = string.Empty;
        public string OperatorId { get; set; } = string.Empty;
        public string Details { get; set; } = string.Empty;
        public string TamperChecksum { get; set; } = string.Empty;
    }

    public class EvaluationRecord
    {
        public int Id { get; set; }
        public string SessionId { get; set; } = string.Empty;
        public string PatientHash { get; set; } = string.Empty;
        public string ImagePath { get; set; } = string.Empty;
        public string Mode { get; set; } = string.Empty;
        public int HotspotCount { get; set; }
        public double MaxDeltaT { get; set; }
        public string HighestRisk { get; set; } = string.Empty;
        public double ExecutionTimeMs { get; set; }
        public DateTime Timestamp { get; set; }
    }

    public class DatabaseService : IDisposable
    {
        private readonly string _connectionString;
        private SqliteConnection? _memoryKeepAlive;
        private bool _disposed;

        public DatabaseService(string dbPath = "ignite_medical.db")
        {
            if (string.Equals(dbPath, ":memory:", StringComparison.OrdinalIgnoreCase))
            {
                string memName = $"ignite_mem_{Guid.NewGuid():N}";
                _connectionString = $"Data Source={memName};Mode=Memory;Cache=Shared";
                _memoryKeepAlive = new SqliteConnection(_connectionString);
                _memoryKeepAlive.Open();
            }
            else if (string.Equals(dbPath, "ignite_medical.db", StringComparison.OrdinalIgnoreCase))
            {
                string appDataDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "IGNITE");
                Directory.CreateDirectory(appDataDir);
                string targetDbPath = Path.Combine(appDataDir, "ignite_medical.db");

                // Migrate legacy ./ignite_medical.db once if target does not exist yet
                string legacyDbPath = Path.GetFullPath("ignite_medical.db");
                if (!File.Exists(targetDbPath) && File.Exists(legacyDbPath))
                {
                    try
                    {
                        File.Copy(legacyDbPath, targetDbPath, overwrite: false);
                    }
                    catch
                    {
                        // Ignore migration copy errors if legacy DB is locked
                    }
                }

                _connectionString = $"Data Source={targetDbPath}";
            }
            else
            {
                string fullPath = Path.GetFullPath(dbPath);
                string? dir = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                _connectionString = $"Data Source={fullPath}";
            }

            InitializeDatabase();
        }

        private SqliteConnection OpenConnection()
        {
            var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var pragma = new SqliteCommand("PRAGMA foreign_keys = ON;", conn);
            pragma.ExecuteNonQuery();
            return conn;
        }

        private void InitializeDatabase()
        {
            using var conn = OpenConnection();

            string initSql = @"
                PRAGMA foreign_keys = ON;

                CREATE TABLE IF NOT EXISTS patients (
                    patient_id TEXT PRIMARY KEY,
                    created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                    notes TEXT
                );

                CREATE TABLE IF NOT EXISTS sessions (
                    session_id TEXT PRIMARY KEY,
                    patient_id TEXT NOT NULL REFERENCES patients(patient_id) ON DELETE CASCADE,
                    examiner TEXT NOT NULL,
                    timestamp DATETIME DEFAULT CURRENT_TIMESTAMP,
                    study_type TEXT DEFAULT 'PODIATRIC_SCREENING'
                );

                CREATE TABLE IF NOT EXISTS evaluations (
                    eval_id INTEGER PRIMARY KEY AUTOINCREMENT,
                    session_id TEXT NOT NULL REFERENCES sessions(session_id) ON DELETE CASCADE,
                    image_path TEXT NOT NULL,
                    image_hash TEXT NOT NULL,
                    analysis_mode TEXT NOT NULL,
                    threshold_mode TEXT NOT NULL,
                    k_factor REAL NOT NULL,
                    hotspot_count INTEGER NOT NULL,
                    max_delta_t REAL,
                    highest_risk TEXT NOT NULL,
                    execution_time_ms REAL NOT NULL,
                    timestamp DATETIME DEFAULT CURRENT_TIMESTAMP
                );

                CREATE TABLE IF NOT EXISTS audit_log (
                    log_id INTEGER PRIMARY KEY AUTOINCREMENT,
                    timestamp DATETIME DEFAULT CURRENT_TIMESTAMP,
                    action TEXT NOT NULL,
                    operator_id TEXT NOT NULL,
                    details TEXT,
                    tamper_checksum TEXT
                );

                CREATE TABLE IF NOT EXISTS patient_profiles (
                    patient_hash TEXT PRIMARY KEY,
                    display_name TEXT,
                    birth_year INTEGER,
                    sex TEXT,
                    affected_side TEXT,
                    indication TEXT,
                    has_diabetes INTEGER,
                    has_neuropathy INTEGER,
                    has_pavk INTEGER,
                    acclimatization_min INTEGER,
                    physician_name TEXT,
                    clinic_name TEXT,
                    notes TEXT,
                    updated_at TEXT
                );

                CREATE TABLE IF NOT EXISTS study_annotations (
                    image_key TEXT PRIMARY KEY,
                    patient_hash TEXT,
                    json_payload TEXT,
                    updated_at TEXT
                );
            ";

            using var cmd = new SqliteCommand(initSql, conn);
            cmd.ExecuteNonQuery();
        }

        public string EnsurePatient(string rawIdentifier)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(rawIdentifier + "_IGNITE_SALT_2026"));
            string anonId = "ANON-" + Convert.ToHexString(hash).Substring(0, 8);

            using var conn = OpenConnection();
            EnsurePatientIdExists(conn, anonId, "Pseudonymisiert nach DSGVO Art. 4 Abs. 5");

            return anonId;
        }

        private static void EnsurePatientIdExists(SqliteConnection conn, string patientId, string defaultNotes)
        {
            const string insert = "INSERT OR IGNORE INTO patients (patient_id, notes) VALUES (@id, @notes)";
            using var cmd = new SqliteCommand(insert, conn);
            cmd.Parameters.AddWithValue("@id", patientId);
            cmd.Parameters.AddWithValue("@notes", defaultNotes);
            cmd.ExecuteNonQuery();
        }

        public void LogEvaluation(string patientId, string imagePath, string mode, int hotspotCount, double maxDeltaT, string highestRisk, double execMs)
        {
            string sessionId = "SESS-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string imageHash = ComputeImageOrPathSha256(imagePath);

            using (var conn = OpenConnection())
            {
                EnsurePatientIdExists(conn, patientId, "Pseudonymisiert nach DSGVO Art. 4 Abs. 5");

                // Insert session
                using (var cmdSess = new SqliteCommand("INSERT INTO sessions (session_id, patient_id, examiner) VALUES (@sid, @pid, @examiner)", conn))
                {
                    cmdSess.Parameters.AddWithValue("@sid", sessionId);
                    cmdSess.Parameters.AddWithValue("@pid", patientId);
                    cmdSess.Parameters.AddWithValue("@examiner", Environment.UserName);
                    cmdSess.ExecuteNonQuery();
                }

                // Insert evaluation
                using (var cmdEval = new SqliteCommand(@"
                    INSERT INTO evaluations (session_id, image_path, image_hash, analysis_mode, threshold_mode, k_factor, hotspot_count, max_delta_t, highest_risk, execution_time_ms)
                    VALUES (@sid, @path, @hash, @mode, 'MAD', 2.5, @cnt, @delta, @risk, @exec)", conn))
                {
                    cmdEval.Parameters.AddWithValue("@sid", sessionId);
                    cmdEval.Parameters.AddWithValue("@path", imagePath ?? string.Empty);
                    cmdEval.Parameters.AddWithValue("@hash", imageHash);
                    cmdEval.Parameters.AddWithValue("@mode", mode);
                    cmdEval.Parameters.AddWithValue("@cnt", hotspotCount);
                    cmdEval.Parameters.AddWithValue("@delta", maxDeltaT);
                    cmdEval.Parameters.AddWithValue("@risk", highestRisk);
                    cmdEval.Parameters.AddWithValue("@exec", execMs);
                    cmdEval.ExecuteNonQuery();
                }
            }

            // Log chained audit entry
            LogAuditAction("ANALYZE_IMAGE", $"Scan analysiert ({mode}): {hotspotCount} Herde gefunden, Risiko={highestRisk}");
        }

        private static string ComputeImageOrPathSha256(string? imagePath)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(imagePath) && File.Exists(imagePath))
                {
                    using var fs = File.OpenRead(imagePath);
                    return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
                }
            }
            catch
            {
                // Fallback to path hash if file cannot be opened
            }

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(imagePath ?? string.Empty))).ToLowerInvariant();
        }

        private static string ComputeAuditChecksum(string prev, string ts, string user, string action, string details)
        {
            string payload = $"{prev}|{ts}|{user}|{action}|{details}";
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
        }

        public void LogAuditAction(string action, string details)
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            string prev = "GENESIS";
            using (var cmdPrev = new SqliteCommand("SELECT tamper_checksum FROM audit_log ORDER BY log_id DESC LIMIT 1", conn, tx))
            {
                object? val = cmdPrev.ExecuteScalar();
                if (val is string s && !string.IsNullOrWhiteSpace(s))
                {
                    prev = s;
                }
            }

            string ts = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            string user = Environment.UserName;
            string safeAction = action ?? string.Empty;
            string safeDetails = details ?? string.Empty;
            string checksum = ComputeAuditChecksum(prev, ts, user, safeAction, safeDetails);

            using (var cmd = new SqliteCommand(
                "INSERT INTO audit_log (timestamp, action, operator_id, details, tamper_checksum) VALUES (@ts, @act, @op, @det, @chk)",
                conn, tx))
            {
                cmd.Parameters.AddWithValue("@ts", ts);
                cmd.Parameters.AddWithValue("@act", safeAction);
                cmd.Parameters.AddWithValue("@op", user);
                cmd.Parameters.AddWithValue("@det", safeDetails);
                cmd.Parameters.AddWithValue("@chk", checksum);
                cmd.ExecuteNonQuery();
            }

            tx.Commit();
        }

        public List<EvaluationRecord> GetRecentEvaluations()
        {
            var list = new List<EvaluationRecord>();
            using var conn = OpenConnection();

            string sql = @"
                SELECT e.eval_id, e.session_id, s.patient_id, e.image_path, e.analysis_mode, e.hotspot_count, e.max_delta_t, e.highest_risk, e.execution_time_ms, e.timestamp
                FROM evaluations e
                JOIN sessions s ON e.session_id = s.session_id
                ORDER BY e.timestamp DESC, e.eval_id DESC LIMIT 50";

            using var cmd = new SqliteCommand(sql, conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new EvaluationRecord
                {
                    Id = reader.GetInt32(0),
                    SessionId = reader.GetString(1),
                    PatientHash = reader.GetString(2),
                    ImagePath = reader.GetString(3),
                    Mode = reader.GetString(4),
                    HotspotCount = reader.GetInt32(5),
                    MaxDeltaT = reader.IsDBNull(6) ? 0.0 : reader.GetDouble(6),
                    HighestRisk = reader.GetString(7),
                    ExecutionTimeMs = reader.GetDouble(8),
                    Timestamp = reader.GetDateTime(9)
                });
            }
            return list;
        }

        public List<AuditEntry> GetRecentAuditLogs(int limit = 100)
        {
            var list = new List<AuditEntry>();
            int clampedLimit = Math.Clamp(limit, 1, 5000);
            using var conn = OpenConnection();

            const string sql = @"
                SELECT log_id, timestamp, action, operator_id, COALESCE(details, ''), COALESCE(tamper_checksum, '')
                FROM audit_log
                ORDER BY log_id DESC
                LIMIT @lim";

            using var cmd = new SqliteCommand(sql, conn);
            cmd.Parameters.AddWithValue("@lim", clampedLimit);
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                string tsRaw = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                if (!DateTime.TryParse(tsRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime parsedTs))
                {
                    DateTime.TryParse(tsRaw, out parsedTs);
                }

                list.Add(new AuditEntry
                {
                    Id = reader.GetInt32(0),
                    Timestamp = parsedTs,
                    Action = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                    OperatorId = reader.IsDBNull(3) ? string.Empty : reader.GetString(3),
                    Details = reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                    TamperChecksum = reader.IsDBNull(5) ? string.Empty : reader.GetString(5)
                });
            }

            return list;
        }

        public (bool IsValid, int CheckedCount, string StatusText) VerifyAuditChainIntegrity()
        {
            using var conn = OpenConnection();
            const string sql = @"
                SELECT log_id, COALESCE(timestamp, ''), COALESCE(action, ''), COALESCE(operator_id, ''), COALESCE(details, ''), COALESCE(tamper_checksum, '')
                FROM audit_log
                ORDER BY log_id ASC";

            using var cmd = new SqliteCommand(sql, conn);
            using var reader = cmd.ExecuteReader();

            string prev = "GENESIS";
            int checkedCount = 0;
            int legacyCount = 0;
            bool chainStarted = false;

            while (reader.Read())
            {
                int id = reader.GetInt32(0);
                string ts = reader.GetString(1);
                string action = reader.GetString(2);
                string user = reader.GetString(3);
                string details = reader.GetString(4);
                string storedChecksum = reader.GetString(5);

                if (string.IsNullOrWhiteSpace(storedChecksum))
                {
                    if (!chainStarted)
                    {
                        legacyCount++;
                        continue;
                    }

                    return (false, checkedCount, $"Fehlende Hash-Signatur bei Audit-Eintrag #{id}.");
                }

                chainStarted = true;
                string expected = ComputeAuditChecksum(prev, ts, user, action, details);
                checkedCount++;

                if (!string.Equals(storedChecksum, expected, StringComparison.OrdinalIgnoreCase))
                {
                    return (false, checkedCount, $"Hash-Kette verletzt bei Audit-Eintrag #{id} (Manipulation oder Inkonsistenz).");
                }

                prev = storedChecksum;
            }

            if (checkedCount == 0 && legacyCount == 0)
            {
                return (true, 0, "Audit-Protokoll ist leer (GENESIS-Zustand integer).");
            }

            if (checkedCount == 0 && legacyCount > 0)
            {
                return (true, 0, $"Nur Alt-Einträge ohne Signatur vorhanden ({legacyCount} Zeilen).");
            }

            return legacyCount > 0
                ? (true, checkedCount, $"SHA-256 Hash-Kette integer ({checkedCount} Einträge verifiziert, {legacyCount} unsignierte Altdaten).")
                : (true, checkedCount, $"SHA-256 Hash-Kette integer ({checkedCount} Einträge verifiziert).");
        }

        public void SavePatientProfile(PatientCaseRecord profile)
        {
            if (profile == null || string.IsNullOrWhiteSpace(profile.PatientHash))
                return;

            using var conn = OpenConnection();
            EnsurePatientIdExists(conn, profile.PatientHash, "Pseudonymisiert nach DSGVO Art. 4 Abs. 5");

            DateTime stamp = profile.ExamTimestamp != default ? profile.ExamTimestamp : DateTime.Now;
            string updatedAt = stamp.ToString("O", CultureInfo.InvariantCulture);

            const string sql = @"
                INSERT INTO patient_profiles (
                    patient_hash, display_name, birth_year, sex, affected_side, indication,
                    has_diabetes, has_neuropathy, has_pavk, acclimatization_min,
                    physician_name, clinic_name, notes, updated_at
                )
                VALUES (
                    @hash, @name, @birth, @sex, @side, @ind,
                    @diab, @neuro, @pavk, @acclim,
                    @phys, @clinic, @notes, @updated
                )
                ON CONFLICT(patient_hash) DO UPDATE SET
                    display_name = excluded.display_name,
                    birth_year = excluded.birth_year,
                    sex = excluded.sex,
                    affected_side = excluded.affected_side,
                    indication = excluded.indication,
                    has_diabetes = excluded.has_diabetes,
                    has_neuropathy = excluded.has_neuropathy,
                    has_pavk = excluded.has_pavk,
                    acclimatization_min = excluded.acclimatization_min,
                    physician_name = excluded.physician_name,
                    clinic_name = excluded.clinic_name,
                    notes = excluded.notes,
                    updated_at = excluded.updated_at;";

            using var cmd = new SqliteCommand(sql, conn);
            cmd.Parameters.AddWithValue("@hash", profile.PatientHash);
            cmd.Parameters.AddWithValue("@name", profile.DisplayName ?? string.Empty);
            cmd.Parameters.AddWithValue("@birth", profile.BirthYear.HasValue ? profile.BirthYear.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("@sex", profile.Sex ?? string.Empty);
            cmd.Parameters.AddWithValue("@side", profile.AffectedSide ?? string.Empty);
            cmd.Parameters.AddWithValue("@ind", profile.ClinicalIndication ?? string.Empty);
            cmd.Parameters.AddWithValue("@diab", profile.HasDiabetes ? 1 : 0);
            cmd.Parameters.AddWithValue("@neuro", profile.HasNeuropathy ? 1 : 0);
            cmd.Parameters.AddWithValue("@pavk", profile.HasPavk ? 1 : 0);
            cmd.Parameters.AddWithValue("@acclim", profile.AcclimatizationMinutes);
            cmd.Parameters.AddWithValue("@phys", profile.PhysicianName ?? string.Empty);
            cmd.Parameters.AddWithValue("@clinic", profile.ClinicName ?? string.Empty);
            cmd.Parameters.AddWithValue("@notes", profile.ClinicalNotes ?? string.Empty);
            cmd.Parameters.AddWithValue("@updated", updatedAt);
            cmd.ExecuteNonQuery();
        }

        public PatientCaseRecord? GetPatientProfile(string patientHash)
        {
            if (string.IsNullOrWhiteSpace(patientHash))
                return null;

            using var conn = OpenConnection();
            const string sql = @"
                SELECT patient_hash, display_name, birth_year, sex, affected_side, indication,
                       has_diabetes, has_neuropathy, has_pavk, acclimatization_min,
                       physician_name, clinic_name, notes, updated_at
                FROM patient_profiles
                WHERE patient_hash = @hash
                LIMIT 1";

            using var cmd = new SqliteCommand(sql, conn);
            cmd.Parameters.AddWithValue("@hash", patientHash);
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? ReadPatientProfile(reader) : null;
        }

        public List<PatientCaseRecord> GetAllPatientProfiles()
        {
            var list = new List<PatientCaseRecord>();
            using var conn = OpenConnection();
            const string sql = @"
                SELECT patient_hash, display_name, birth_year, sex, affected_side, indication,
                       has_diabetes, has_neuropathy, has_pavk, acclimatization_min,
                       physician_name, clinic_name, notes, updated_at
                FROM patient_profiles
                ORDER BY updated_at DESC";

            using var cmd = new SqliteCommand(sql, conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(ReadPatientProfile(reader));
            }
            return list;
        }

        private static PatientCaseRecord ReadPatientProfile(SqliteDataReader reader)
        {
            string updatedRaw = reader.IsDBNull(13) ? string.Empty : reader.GetString(13);
            if (!DateTime.TryParse(updatedRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime examTs))
            {
                if (!DateTime.TryParse(updatedRaw, out examTs))
                    examTs = DateTime.Now;
            }

            return new PatientCaseRecord
            {
                PatientHash = reader.GetString(0),
                DisplayName = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                BirthYear = reader.IsDBNull(2) ? null : reader.GetInt32(2),
                Sex = reader.IsDBNull(3) ? string.Empty : reader.GetString(3),
                AffectedSide = reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                ClinicalIndication = reader.IsDBNull(5) ? string.Empty : reader.GetString(5),
                HasDiabetes = !reader.IsDBNull(6) && reader.GetInt32(6) != 0,
                HasNeuropathy = !reader.IsDBNull(7) && reader.GetInt32(7) != 0,
                HasPavk = !reader.IsDBNull(8) && reader.GetInt32(8) != 0,
                AcclimatizationMinutes = reader.IsDBNull(9) ? 0 : reader.GetInt32(9),
                PhysicianName = reader.IsDBNull(10) ? string.Empty : reader.GetString(10),
                ClinicName = reader.IsDBNull(11) ? string.Empty : reader.GetString(11),
                ClinicalNotes = reader.IsDBNull(12) ? string.Empty : reader.GetString(12),
                ExamTimestamp = examTs
            };
        }

        public void SaveStudyAnnotations(string imageKey, string patientHash, string jsonPayload)
        {
            if (string.IsNullOrWhiteSpace(imageKey))
                return;

            using var conn = OpenConnection();
            string updatedAt = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);

            const string sql = @"
                INSERT INTO study_annotations (image_key, patient_hash, json_payload, updated_at)
                VALUES (@key, @pid, @payload, @updated)
                ON CONFLICT(image_key) DO UPDATE SET
                    patient_hash = excluded.patient_hash,
                    json_payload = excluded.json_payload,
                    updated_at = excluded.updated_at;";

            using var cmd = new SqliteCommand(sql, conn);
            cmd.Parameters.AddWithValue("@key", imageKey);
            cmd.Parameters.AddWithValue("@pid", patientHash ?? string.Empty);
            cmd.Parameters.AddWithValue("@payload", jsonPayload ?? string.Empty);
            cmd.Parameters.AddWithValue("@updated", updatedAt);
            cmd.ExecuteNonQuery();
        }

        public string? LoadStudyAnnotations(string imageKey)
        {
            if (string.IsNullOrWhiteSpace(imageKey))
                return null;

            using var conn = OpenConnection();
            const string sql = "SELECT json_payload FROM study_annotations WHERE image_key = @key LIMIT 1";
            using var cmd = new SqliteCommand(sql, conn);
            cmd.Parameters.AddWithValue("@key", imageKey);
            object? result = cmd.ExecuteScalar();
            return result is string payload ? payload : null;
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _memoryKeepAlive?.Dispose();
            _memoryKeepAlive = null;
            GC.SuppressFinalize(this);
        }
    }
}
