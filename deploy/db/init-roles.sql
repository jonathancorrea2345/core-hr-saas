-- Run by a superuser on each database. Safe to run again.
-- Passwords are assigned separately from the environment.

-- Roles belong to the whole cluster, so they are created only once.
DO $$
BEGIN
    -- Owns the schema and runs migrations.
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'corehr_migrator') THEN
        CREATE ROLE corehr_migrator LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
    END IF;

    -- Used by the API. Owns nothing and is subject to Row-Level Security.
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'corehr_app') THEN
        CREATE ROLE corehr_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
    END IF;
END
$$;

-- Applied on every run, so a role that already existed cannot keep extra privileges.
ALTER ROLE corehr_migrator LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
ALTER ROLE corehr_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;

GRANT USAGE, CREATE ON SCHEMA public TO corehr_migrator;
GRANT USAGE ON SCHEMA public TO corehr_app;
