\getenv app_pw VONTA_APP_USER_PASSWORD

CREATE USER vonta_genta_app_user WITH PASSWORD :'app_pw';
GRANT CONNECT ON DATABASE vonta_genta_db TO vonta_genta_app_user;

\c vonta_genta_db
GRANT USAGE ON SCHEMA public TO vonta_genta_app_user;

-- The tables don't exist yet. These apply to every table and sequence that the
-- migrations create as vonta_genta_db_user, now and in later scripts.
ALTER DEFAULT PRIVILEGES FOR ROLE vonta_genta_db_user IN SCHEMA public
  GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO vonta_genta_app_user;
ALTER DEFAULT PRIVILEGES FOR ROLE vonta_genta_db_user IN SCHEMA public
  GRANT USAGE, SELECT ON SEQUENCES TO vonta_genta_app_user;
