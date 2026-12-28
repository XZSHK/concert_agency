using System;
using System.IO;
using Microsoft.Data.Sqlite;

namespace Avalon;

public static class DatabaseHelper
{
    private static readonly string ConnectionString = BuildConnectionString();
    private static readonly object InitLock = new();
    private static bool _initialized;

    private static string BuildConnectionString()
    {
        var fromEnv = Environment.GetEnvironmentVariable("CONCERT_DB_CONNECTION");
        if (!string.IsNullOrWhiteSpace(fromEnv))
            return fromEnv;

        string baseDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        string dbPath = Path.Combine(baseDir, "concert_agency.db");
        return $"Data Source={dbPath}";
    }

    public static string GetConnectionString() => ConnectionString;

    public static SqliteConnection GetConnection()
    {
        EnsureInitialized();

        var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        Exec(connection, "PRAGMA foreign_keys = ON;");
        return connection;
    }

    private static void EnsureInitialized()
    {
        if (_initialized) return;

        lock (InitLock)
        {
            if (_initialized) return;

            using var connection = new SqliteConnection(ConnectionString);
            connection.Open();
            Exec(connection, "PRAGMA foreign_keys = ON;");

            long rolesTables = Scalar(connection,
                "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'roles';");
            if (rolesTables == 0)
                Exec(connection, SchemaSql);

            long rolesCount = Scalar(connection, "SELECT COUNT(*) FROM roles;");
            if (rolesCount == 0)
                Exec(connection, SeedSql);

            _initialized = true;
        }
    }

    private static void Exec(SqliteConnection connection, string sql)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static long Scalar(SqliteConnection connection, string sql)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    private const string SchemaSql = @"
CREATE TABLE IF NOT EXISTS roles (
  id   INTEGER PRIMARY KEY AUTOINCREMENT,
  name TEXT NOT NULL UNIQUE
);
CREATE TABLE IF NOT EXISTS users (
  id            INTEGER PRIMARY KEY AUTOINCREMENT,
  role_id       INTEGER NOT NULL REFERENCES roles(id) ON UPDATE CASCADE ON DELETE RESTRICT,
  login         TEXT NOT NULL UNIQUE,
  password_hash TEXT NOT NULL,
  full_name     TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS concert_halls (
  id                INTEGER PRIMARY KEY AUTOINCREMENT,
  hall_name         TEXT NOT NULL UNIQUE,
  city              TEXT NOT NULL,
  parterre_capacity INTEGER NOT NULL,
  vip_capacity      INTEGER NOT NULL,
  base_rent_per_day DECIMAL(12,2) NOT NULL
);
CREATE TABLE IF NOT EXISTS concert_events (
  id                INTEGER PRIMARY KEY AUTOINCREMENT,
  hall_id           INTEGER NOT NULL REFERENCES concert_halls(id) ON UPDATE CASCADE ON DELETE RESTRICT,
  artist_group_name TEXT NOT NULL,
  event_date        DATETIME NOT NULL,
  age_restriction   TEXT NOT NULL,
  parterre_price    DECIMAL(12,2) NOT NULL,
  vip_price         DECIMAL(12,2) NOT NULL,
  image_path        TEXT NULL
);
CREATE INDEX IF NOT EXISTS idx_event_date ON concert_events(event_date);
CREATE TABLE IF NOT EXISTS ticket_buyers (
  id                     INTEGER PRIMARY KEY AUTOINCREMENT,
  full_name              TEXT NOT NULL,
  email                  TEXT NOT NULL UNIQUE,
  phone                  TEXT NULL,
  has_promo_subscription INTEGER NOT NULL DEFAULT 0,
  password               TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS ticket_orders (
  id              INTEGER PRIMARY KEY AUTOINCREMENT,
  order_reference TEXT NOT NULL UNIQUE,
  user_id         INTEGER NULL REFERENCES users(id) ON UPDATE CASCADE ON DELETE SET NULL,
  buyer_id        INTEGER NOT NULL REFERENCES ticket_buyers(id) ON UPDATE CASCADE ON DELETE RESTRICT,
  event_id        INTEGER NOT NULL REFERENCES concert_events(id) ON UPDATE CASCADE ON DELETE RESTRICT,
  order_datetime  DATETIME NOT NULL,
  service_fee     DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  total_amount    DECIMAL(12,2) NOT NULL,
  status          TEXT NOT NULL,
  cancel_reason   TEXT NULL
);
CREATE INDEX IF NOT EXISTS idx_orders_event  ON ticket_orders(event_id);
CREATE INDEX IF NOT EXISTS idx_orders_buyer  ON ticket_orders(buyer_id);
CREATE INDEX IF NOT EXISTS idx_orders_status ON ticket_orders(status);
CREATE TABLE IF NOT EXISTS ticket_order_seats (
  id              INTEGER PRIMARY KEY AUTOINCREMENT,
  order_id        INTEGER NOT NULL REFERENCES ticket_orders(id) ON UPDATE CASCADE ON DELETE CASCADE,
  sector_type     TEXT NOT NULL,
  row_num         INTEGER NOT NULL,
  seat_num        INTEGER NOT NULL,
  base_seat_price DECIMAL(12,2) NOT NULL,
  final_seat_cost DECIMAL(12,2) NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_seats_order ON ticket_order_seats(order_id);
CREATE TABLE IF NOT EXISTS venue_requests (
  id         INTEGER PRIMARY KEY AUTOINCREMENT,
  hall_id    INTEGER NOT NULL REFERENCES concert_halls(id) ON UPDATE CASCADE ON DELETE RESTRICT,
  artist_name TEXT NOT NULL,
  event_date DATETIME NOT NULL,
  comment    TEXT NULL,
  status     TEXT NOT NULL DEFAULT 'На согласовании',
  created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_venue_status ON venue_requests(status);
CREATE TABLE IF NOT EXISTS rider_estimates (
  id            INTEGER PRIMARY KEY AUTOINCREMENT,
  title         TEXT NOT NULL,
  sound         DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  light         DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  backline      DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  transport     DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  accommodation DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  catering      DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  insurance     DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  other         DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  total         DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  created_at    DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
);
CREATE TABLE IF NOT EXISTS event_sector_quotas (
  id          INTEGER PRIMARY KEY AUTOINCREMENT,
  event_id    INTEGER NOT NULL REFERENCES concert_events(id) ON UPDATE CASCADE ON DELETE CASCADE,
  sector_type TEXT NOT NULL,
  quota       INTEGER NOT NULL,
  UNIQUE (event_id, sector_type)
);
";

    private const string SeedSql = @"
INSERT INTO roles (name)
SELECT 'Менеджер билетной программы' WHERE NOT EXISTS (SELECT 1 FROM roles WHERE name = 'Менеджер билетной программы');
INSERT INTO roles (name)
SELECT 'Продюсер гастрольных туров' WHERE NOT EXISTS (SELECT 1 FROM roles WHERE name = 'Продюсер гастрольных туров');
INSERT INTO roles (name)
SELECT 'Клиент' WHERE NOT EXISTS (SELECT 1 FROM roles WHERE name = 'Клиент');

INSERT INTO users (role_id, login, password_hash, full_name)
SELECT r.id, 'manager', '866485796cfa8d7c0cf7111640205b83076433547577511d81f8030ae99ecea5', 'Козлов Артём Юрьевич'
FROM roles r WHERE r.name = 'Менеджер билетной программы'
  AND NOT EXISTS (SELECT 1 FROM users WHERE login = 'manager');
INSERT INTO users (role_id, login, password_hash, full_name)
SELECT r.id, 'producer', 'f4156105c167be3a85ad995b661a701a54aaec63c12af53a146d57183aad4fa2', 'Орлова Ольга Дмитриевна'
FROM roles r WHERE r.name = 'Продюсер гастрольных туров'
  AND NOT EXISTS (SELECT 1 FROM users WHERE login = 'producer');
INSERT INTO users (role_id, login, password_hash, full_name)
SELECT r.id, 'client', 'cfdcd3b30e1825919bc5d6dcccb350c7a277c827a2bea74711f105b54f50f966', 'Новиков Андрей Сергеевич'
FROM roles r WHERE r.name = 'Клиент'
  AND NOT EXISTS (SELECT 1 FROM users WHERE login = 'client');

INSERT INTO concert_halls (hall_name, city, parterre_capacity, vip_capacity, base_rent_per_day)
SELECT t.hall_name, t.city, t.p, t.v, t.rent
FROM (
  SELECT 'Кремлёвский зал Кемерово' AS hall_name, 'Кемерово' AS city, 1200 AS p, 250 AS v, 250000.00 AS rent
  UNION ALL SELECT 'Дворец культуры «Горизонт»', 'Новокузнецк', 900, 180, 150000.00
  UNION ALL SELECT 'Арена Северная', 'Кемерово', 5000, 800, 600000.00
  UNION ALL SELECT 'Кузбасская филармония', 'Кемерово', 800, 300, 320000.00
  UNION ALL SELECT 'Дворец спорта «Прометей»', 'Кемерово', 3500, 500, 450000.00
  UNION ALL SELECT 'Дом актёрского мастерства', 'Ленинск-Кузнецкий', 400, 80, 90000.00
) t
WHERE NOT EXISTS (SELECT 1 FROM concert_halls h WHERE h.hall_name = t.hall_name);

INSERT INTO concert_events (hall_id, artist_group_name, event_date, age_restriction, parterre_price, vip_price, image_path)
SELECT src.hall_id, src.artist, src.event_date, src.age, src.p, src.v, src.img
FROM (
  SELECT (SELECT id FROM concert_halls ORDER BY id LIMIT 1 OFFSET 0) AS hall_id,
         'Северное сияние' AS artist, '2026-12-05 20:00:00' AS event_date, '16+' AS age,
         1800.00 AS p, 4800.00 AS v, 'afisha_severnoe_siyanie.jpg' AS img
  UNION ALL
  SELECT (SELECT id FROM concert_halls ORDER BY id LIMIT 1 OFFSET 1),
         'Мята Лемон', '2026-12-12 19:00:00', '12+', 1200.00, 3600.00, 'afisha_myata_lemon.jpg'
  UNION ALL
  SELECT (SELECT id FROM concert_halls ORDER BY id LIMIT 1 OFFSET 2),
         'Анна Волкова', '2026-12-19 19:30:00', '12+', 2500.00, 6500.00, 'afisha_anna_volkova.jpg'
  UNION ALL
  SELECT (SELECT id FROM concert_halls ORDER BY id LIMIT 1 OFFSET 3),
         'Оркестр русских народных инструментов', '2026-12-26 19:00:00', '6+', 900.00, 2800.00, 'afisha_russkie_narodnye.jpg'
  UNION ALL
  SELECT (SELECT id FROM concert_halls ORDER BY id LIMIT 1 OFFSET 0),
         'Монтевидео (джаз-квинтет)', '2027-01-09 19:00:00', '6+', 1500.00, 4000.00, 'afisha_montevideo.jpg'
  UNION ALL
  SELECT (SELECT id FROM concert_halls ORDER BY id LIMIT 1 OFFSET 1),
         'TIDAL ECHO', '2027-01-16 22:00:00', '18+', 2200.00, 7500.00, 'afisha_tidal_echo.jpg'
  UNION ALL
  SELECT (SELECT id FROM concert_halls ORDER BY id LIMIT 1 OFFSET 2),
         'Зимняя сказка (симфонический оркестр)', '2027-01-30 18:00:00', '6+', 2000.00, 5500.00, 'afisha_zimnyaya_skazka.jpg'
  UNION ALL
  SELECT (SELECT id FROM concert_halls ORDER BY id LIMIT 1 OFFSET 3),
         'Классическая симфония', '2027-02-13 19:00:00', '6+', 1600.00, 4200.00, 'afisha_klassicheskaya_simfoniya.jpg'
  UNION ALL
  SELECT (SELECT id FROM concert_halls ORDER BY id LIMIT 1 OFFSET 4),
         'Этно Кузбасс — фольклорный ансамбль', '2027-02-27 18:30:00', '6+', 700.00, 2200.00, 'afisha_etno_kuzbass.jpg'
  UNION ALL
  SELECT (SELECT id FROM concert_halls ORDER BY id LIMIT 1 OFFSET 5),
         'Таисия Полякова — камерный вечер', '2027-03-14 19:00:00', '12+', 1400.00, 3900.00, 'afisha_taisia_polyakova.jpg'
  UNION ALL
  SELECT (SELECT id FROM concert_halls ORDER BY id LIMIT 1 OFFSET 0),
         'Космос: планетарий-шоу с оркестром', '2027-03-28 20:00:00', '6+', 1700.00, 4600.00, 'afisha_kosmos_shou.jpg'
  UNION ALL
  SELECT (SELECT id FROM concert_halls ORDER BY id LIMIT 1 OFFSET 4),
         'Весенний балет «Лебединое озеро»', '2027-04-11 19:00:00', '12+', 2800.00, 7800.00, 'afisha_lebedinoe_ozero.jpg'
) src
WHERE NOT EXISTS (
  SELECT 1 FROM concert_events e WHERE e.artist_group_name = src.artist AND e.event_date = src.event_date
);

INSERT INTO ticket_buyers (full_name, email, phone, has_promo_subscription, password)
SELECT t.full_name, t.email, t.phone, t.promo, 'e547bd13228250dfb4c7df1d1ebb78cfd9f2ada56ebb0c425d35829dd3ac4ae8'
FROM (
  SELECT 'Иван Петров Борисович' AS full_name, 'ivan.petrov@example.com' AS email, '+7 (900) 111-22-33' AS phone, 1 AS promo
  UNION ALL SELECT 'Мария Смирнова Юрьевна', 'maria.smirnova@example.com', '+7 (900) 222-33-44', 0
  UNION ALL SELECT 'Дмитрий Кузнецов Олегович', 'd.kuznetsov@example.com', '+7 (900) 333-44-55', 1
  UNION ALL SELECT 'Елена Васильева Сергеевна', 'elena.vas@example.com', '+7 (900) 444-55-66', 0
  UNION ALL SELECT 'Артём Морозов Игоревич', 'a.morozov@example.com', '+7 (900) 555-66-77', 0
) t
WHERE NOT EXISTS (SELECT 1 FROM ticket_buyers b WHERE b.email = t.email);

INSERT INTO ticket_orders (order_reference, user_id, buyer_id, event_id, order_datetime, service_fee, total_amount, status, cancel_reason)
SELECT src.ref, src.uid, src.bid, src.eid, src.dt, src.fee, src.total, src.status, src.reason
FROM (
  SELECT 'PR23-KTZ-2026-00001' AS ref,
         (SELECT id FROM users WHERE login = 'client') AS uid,
         (SELECT id FROM ticket_buyers WHERE email = 'ivan.petrov@example.com') AS bid,
         (SELECT id FROM concert_events WHERE artist_group_name = 'Мята Лемон') AS eid,
         '2026-11-18 10:15:00' AS dt, 0.00 AS fee, 5300.00 AS total,
         'Бронь (15 мин)' AS status, NULL AS reason
  UNION ALL SELECT 'PR23-KTZ-2026-00002', (SELECT id FROM users WHERE login = 'manager'),
         (SELECT id FROM ticket_buyers WHERE email = 'maria.smirnova@example.com'),
         (SELECT id FROM concert_events WHERE artist_group_name = 'Анна Волкова'),
         '2026-11-18 12:40:00', 1400.00, 15400.00, 'Оплачен', NULL
  UNION ALL SELECT 'PR23-KTZ-2026-00003', (SELECT id FROM users WHERE login = 'client'),
         (SELECT id FROM ticket_buyers WHERE email = 'd.kuznetsov@example.com'),
         (SELECT id FROM concert_events WHERE artist_group_name = 'Анна Волкова'),
         '2026-11-19 09:05:00', 0.00, 2500.00, 'Выписан', NULL
  UNION ALL SELECT 'PR23-KTZ-2026-00004', (SELECT id FROM users WHERE login = 'client'),
         (SELECT id FROM ticket_buyers WHERE email = 'elena.vas@example.com'),
         (SELECT id FROM concert_events WHERE artist_group_name = 'Северное сияние'),
         '2026-11-19 15:30:00', 180.00, 1980.00, 'Возврат билета',
         'Покупатель отказался от поездки, возврат оформлен по заявлению'
  UNION ALL SELECT 'PR23-KTZ-2026-00005', (SELECT id FROM users WHERE login = 'manager'),
         (SELECT id FROM ticket_buyers WHERE email = 'a.morozov@example.com'),
         (SELECT id FROM concert_events WHERE artist_group_name = 'Монтевидео (джаз-квинтет)'),
         '2026-11-20 11:00:00', 750.00, 8250.00, 'Контроль на входе пройден', NULL
  UNION ALL SELECT 'PR23-KTZ-2026-00006', (SELECT id FROM users WHERE login = 'client'),
         (SELECT id FROM ticket_buyers WHERE email = 'maria.smirnova@example.com'),
         (SELECT id FROM concert_events WHERE artist_group_name = 'TIDAL ECHO'),
         '2026-11-20 13:25:00', 800.00, 8800.00, 'Бронь (15 мин)', NULL
  UNION ALL SELECT 'PR23-KTZ-2026-00007', (SELECT id FROM users WHERE login = 'manager'),
         (SELECT id FROM ticket_buyers WHERE email = 'elena.vas@example.com'),
         (SELECT id FROM concert_events WHERE artist_group_name = 'Зимняя сказка (симфонический оркестр)'),
         '2026-11-21 16:45:00', 400.00, 4400.00, 'Оплачен', NULL
  UNION ALL SELECT 'PR23-KTZ-2026-00008', (SELECT id FROM users WHERE login = 'client'),
         (SELECT id FROM ticket_buyers WHERE email = 'ivan.petrov@example.com'),
         (SELECT id FROM concert_events WHERE artist_group_name = 'Зимняя сказка (симфонический оркестр)'),
         '2026-11-22 08:20:00', 0.00, 6000.00, 'Выписан', NULL
) src
WHERE NOT EXISTS (SELECT 1 FROM ticket_orders o WHERE o.order_reference = src.ref);

INSERT INTO ticket_order_seats (order_id, sector_type, row_num, seat_num, base_seat_price, final_seat_cost)
SELECT o.id, s.sector, s.row_num, s.seat_num, s.base, s.final
FROM (
  SELECT 'PR23-KTZ-2026-00001' AS ref, 'Партер' AS sector, 1 AS row_num, 1 AS seat_num, 1200.00 AS base, 1200.00 AS final
  UNION ALL SELECT 'PR23-KTZ-2026-00001', 'VIP', 1, 1, 3600.00, 4100.00
  UNION ALL SELECT 'PR23-KTZ-2026-00002', 'VIP', 1, 1, 6500.00, 7000.00
  UNION ALL SELECT 'PR23-KTZ-2026-00002', 'VIP', 1, 2, 6500.00, 7000.00
  UNION ALL SELECT 'PR23-KTZ-2026-00003', 'Партер', 1, 1, 2500.00, 2500.00
  UNION ALL SELECT 'PR23-KTZ-2026-00004', 'Партер', 1, 1, 1800.00, 1800.00
  UNION ALL SELECT 'PR23-KTZ-2026-00005', 'Партер', 1, 1, 1500.00, 1500.00
  UNION ALL SELECT 'PR23-KTZ-2026-00005', 'Партер', 1, 2, 1500.00, 1500.00
  UNION ALL SELECT 'PR23-KTZ-2026-00005', 'VIP', 1, 1, 4000.00, 4500.00
  UNION ALL SELECT 'PR23-KTZ-2026-00006', 'VIP', 1, 1, 7500.00, 8000.00
  UNION ALL SELECT 'PR23-KTZ-2026-00007', 'Партер', 1, 1, 2000.00, 2000.00
  UNION ALL SELECT 'PR23-KTZ-2026-00007', 'Партер', 1, 2, 2000.00, 2000.00
  UNION ALL SELECT 'PR23-KTZ-2026-00008', 'VIP', 1, 1, 5500.00, 6000.00
) s
JOIN ticket_orders o ON o.order_reference = s.ref
WHERE NOT EXISTS (
  SELECT 1 FROM ticket_order_seats x
  WHERE x.order_id = o.id AND x.sector_type = s.sector AND x.row_num = s.row_num AND x.seat_num = s.seat_num
);

UPDATE concert_events SET image_path = 'afisha_russkie_narodnye.jpg'      WHERE artist_group_name = 'Оркестр русских народных инструментов' AND image_path IS NULL;
UPDATE concert_events SET image_path = 'afisha_klassicheskaya_simfoniya.jpg' WHERE artist_group_name = 'Классическая симфония'            AND image_path IS NULL;
UPDATE concert_events SET image_path = 'afisha_etno_kuzbass.jpg'          WHERE artist_group_name = 'Этно Кузбасс — фольклорный ансамбль'  AND image_path IS NULL;
UPDATE concert_events SET image_path = 'afisha_taisia_polyakova.jpg'      WHERE artist_group_name = 'Таисия Полякова — камерный вечер'      AND image_path IS NULL;
UPDATE concert_events SET image_path = 'afisha_kosmos_shou.jpg'           WHERE artist_group_name = 'Космос: планетарий-шоу с оркестром'    AND image_path IS NULL;
UPDATE concert_events SET image_path = 'afisha_lebedinoe_ozero.jpg'       WHERE artist_group_name = 'Весенний балет «Лебединое озеро»'      AND image_path IS NULL;

INSERT INTO venue_requests (hall_id, artist_name, event_date, status, comment)
SELECT h.id, 'TIDAL ECHO — тур по Кузбассу', '2027-03-20 20:00:00', 'На согласовании',
       'Заявка продюсера под гастрольный тур'
FROM concert_halls h WHERE h.hall_name = 'Арена Северная'
  AND NOT EXISTS (SELECT 1 FROM venue_requests v WHERE v.artist_name = 'TIDAL ECHO — тур по Кузбассу');

INSERT INTO rider_estimates (title, sound, light, backline, transport, accommodation, catering, insurance, other, total)
SELECT 'TIDAL ECHO — тур по Кузбассу',
       85000.00, 60000.00, 120000.00, 150000.00, 90000.00, 45000.00, 20000.00, 30000.00, 600000.00
WHERE NOT EXISTS (SELECT 1 FROM rider_estimates r WHERE r.title = 'TIDAL ECHO — тур по Кузбассу');

INSERT INTO event_sector_quotas (event_id, sector_type, quota)
SELECT e.id, s.sector, s.quota
FROM concert_events e
CROSS JOIN (
  SELECT 'Партер' AS sector, 200 AS quota
  UNION ALL SELECT 'VIP', 50
) s
WHERE e.artist_group_name = 'Зимняя сказка (симфонический оркестр)'
  AND NOT EXISTS (
    SELECT 1 FROM event_sector_quotas q WHERE q.event_id = e.id AND q.sector_type = s.sector
  );

INSERT INTO event_sector_quotas (event_id, sector_type, quota)
SELECT e.id, s.sector, s.quota
FROM concert_events e
CROSS JOIN (
  SELECT 'Партер' AS sector, 3000 AS quota
  UNION ALL SELECT 'VIP', 500
) s
WHERE e.artist_group_name = 'TIDAL ECHO'
  AND NOT EXISTS (
    SELECT 1 FROM event_sector_quotas q WHERE q.event_id = e.id AND q.sector_type = s.sector
  );

INSERT INTO venue_requests (hall_id, artist_name, event_date, status, comment)
SELECT h.id, 'Классическая симфония — гастроль', '2027-02-13 19:00:00', 'Согласована',
       'Демо: подтверждено площадкой, договор подписан'
FROM concert_halls h WHERE h.hall_name = 'Кузбасская филармония'
  AND NOT EXISTS (SELECT 1 FROM venue_requests v WHERE v.artist_name = 'Классическая симфония — гастроль');

INSERT INTO venue_requests (hall_id, artist_name, event_date, status, comment)
SELECT h.id, 'Оркестр русских народных инструментов — гастроль', '2027-12-26 19:00:00', 'Отклонена',
       'Демо: площадка не может принять на эту дату — запрошен перенос'
FROM concert_halls h WHERE h.hall_name = 'Дом актёрского мастерства'
  AND NOT EXISTS (SELECT 1 FROM venue_requests v WHERE v.artist_name = 'Оркестр русских народных инструментов — гастроль');

INSERT INTO rider_estimates (title, sound, light, backline, transport, accommodation, catering, insurance, other, total)
SELECT 'TIDAL ECHO — вариант «Акустика»',
       60000.00, 45000.00, 80000.00, 90000.00, 70000.00, 30000.00, 15000.00, 25000.00, 415000.00
WHERE NOT EXISTS (SELECT 1 FROM rider_estimates r WHERE r.title = 'TIDAL ECHO — вариант «Акустика»');
";
}
