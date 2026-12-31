\set ON_ERROR_STOP on

SELECT 'CREATE ROLE cdu LOGIN' WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cdu') \gexec
ALTER ROLE cdu WITH LOGIN PASSWORD :'cdu_password';

SELECT format('REVOKE ALL ON DATABASE %I FROM cdu', current_database()) \gexec
SELECT format('GRANT CONNECT ON DATABASE %I TO cdu', current_database()) \gexec

ALTER ROLE cdu SET session_preload_libraries = 'age';
ALTER ROLE cdu SET search_path = ag_catalog, "$user", public;
ALTER ROLE cdu SET default_transaction_read_only = on;
ALTER ROLE cdu SET statement_timeout = '30s';

REVOKE ALL ON ALL TABLES IN SCHEMA public, ag_catalog, memory FROM cdu;
REVOKE ALL ON ALL SEQUENCES IN SCHEMA public, ag_catalog, memory FROM cdu;
ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE ALL ON TABLES FROM cdu;
ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE ALL ON SEQUENCES FROM cdu;
ALTER DEFAULT PRIVILEGES IN SCHEMA memory REVOKE ALL ON TABLES FROM cdu;
ALTER DEFAULT PRIVILEGES IN SCHEMA memory REVOKE ALL ON SEQUENCES FROM cdu;

ALTER TABLE orleansstorage ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS cdu_reads ON orleansstorage;
CREATE POLICY cdu_reads ON orleansstorage FOR SELECT TO cdu USING (graintypestring <> 'llm-providers');

GRANT USAGE ON SCHEMA public, ag_catalog, memory TO cdu;
GRANT SELECT ON ALL TABLES IN SCHEMA public, ag_catalog, memory TO cdu;
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT ON TABLES TO cdu;
ALTER DEFAULT PRIVILEGES IN SCHEMA memory GRANT SELECT ON TABLES TO cdu;
