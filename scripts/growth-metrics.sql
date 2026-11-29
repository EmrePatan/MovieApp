-- Read-only growth report from first-party data. Returns counts only, no personal data.
-- Run: psql "<connection string>" -f scripts/growth-metrics.sql
-- "Active" means the user signed in or refreshed a session, or added something to their library.
-- If expired refresh tokens are ever purged, older weeks will read lower than they were.

-- The temporary view disappears with the session; everything after BEGIN is read-only.

CREATE OR REPLACE TEMPORARY VIEW user_activity AS
    SELECT "UserId" AS user_id, "CreatedAtUtc" AS at FROM refresh_tokens
    UNION ALL SELECT "UserId", "CreatedAt" FROM watched_movies
    UNION ALL SELECT "UserId", "CreatedAt" FROM watched_episodes
    UNION ALL SELECT "UserId", "CreatedAt" FROM ratings
    UNION ALL SELECT "UserId", "CreatedAt" FROM reviews
    UNION ALL
        SELECT list."UserId", item."CreatedAt"
        FROM watchlist_items item JOIN watchlists list ON list."Id" = item."WatchlistId";

BEGIN TRANSACTION READ ONLY;

\echo '== Totals =='
SELECT
    count(*) AS registered,
    count(*) FILTER (WHERE "EmailVerifiedAtUtc" IS NOT NULL) AS email_verified,
    count(*) FILTER (WHERE "CreatedAt" >= now() - interval '7 days') AS new_last_7_days,
    count(*) FILTER (WHERE "CreatedAt" >= now() - interval '30 days') AS new_last_30_days
FROM users;

SELECT
    count(DISTINCT user_id) FILTER (WHERE at >= now() - interval '1 day') AS active_1_day,
    count(DISTINCT user_id) FILTER (WHERE at >= now() - interval '7 days') AS active_7_days,
    count(DISTINCT user_id) FILTER (WHERE at >= now() - interval '30 days') AS active_30_days
FROM user_activity;

\echo '== Last 8 weeks =='
SELECT
    week::date AS week_starting,
    (SELECT count(*) FROM users
        WHERE "CreatedAt" >= week AND "CreatedAt" < week + interval '7 days') AS signups,
    (SELECT count(DISTINCT user_id) FROM user_activity
        WHERE at >= week AND at < week + interval '7 days') AS active_users
FROM generate_series(
    date_trunc('week', now()) - interval '7 weeks', date_trunc('week', now()), interval '1 week') AS week
ORDER BY week;

\echo '== Retention: active again in days 7-13 (week 2) and days 30-36 after signing up =='
-- A cohort only counts users whose whole window is already in the past.
SELECT
    count(*) FILTER (WHERE "CreatedAt" < now() - interval '14 days') AS week2_cohort,
    count(*) FILTER (WHERE "CreatedAt" < now() - interval '14 days' AND EXISTS (
        SELECT 1 FROM user_activity a WHERE a.user_id = users."Id"
            AND a.at >= users."CreatedAt" + interval '7 days'
            AND a.at < users."CreatedAt" + interval '14 days')) AS week2_returned,
    count(*) FILTER (WHERE "CreatedAt" < now() - interval '37 days') AS day30_cohort,
    count(*) FILTER (WHERE "CreatedAt" < now() - interval '37 days' AND EXISTS (
        SELECT 1 FROM user_activity a WHERE a.user_id = users."Id"
            AND a.at >= users."CreatedAt" + interval '30 days'
            AND a.at < users."CreatedAt" + interval '37 days')) AS day30_returned
FROM users;

\echo '== Feature adoption (users) =='
SELECT
    (SELECT count(DISTINCT "UserId") FROM watchlists
        WHERE "Name" IN ('IMDb Watchlist', 'Letterboxd Watchlist')) AS imported_a_watchlist,
    (SELECT count(*) FROM user_watch_platform_preferences
        WHERE cardinality("ProviderIds") > 0) AS chose_platforms,
    (SELECT count(DISTINCT "UserId") FROM user_release_notifications
        WHERE "NotificationType" = 'WatchlistAvailable') AS got_availability_alert;

ROLLBACK;
