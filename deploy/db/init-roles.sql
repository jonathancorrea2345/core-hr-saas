-- Run once per database by a superuser. Passwords are assigned separately from the environment.

-- Owns the schema and runs migrations.
CREATE ROLE corehr_migrator LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;

-- Used by the API. Owns nothing and is subject to Row-Level Security.
CREATE ROLE corehr_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;

GRANT USAGE, CREATE ON SCHEMA public TO corehr_migrator;
GRANT USAGE ON SCHEMA public TO corehr_app;
