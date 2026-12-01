-- Одноразовая миграция: удаление устаревшей таблицы app_logs.
-- Логирование исключено из проекта (таблица больше ничем не читается и не пишется).
-- Идемпотентно: IF EXISTS. Данные журнала удаляются безвозвратно;
-- при необходимости сохранить их заранее:
--   mysqldump -u root Concert_Agency app_logs > app_logs_backup.sql
-- Запуск из корня проекта:
--   mysql -u root Concert_Agency < drop_app_logs.sql

DROP TABLE IF EXISTS app_logs;

-- Проверка: строка должна отсутствовать
SELECT table_name FROM information_schema.tables
 WHERE table_schema = 'Concert_Agency' AND table_name = 'app_logs';
