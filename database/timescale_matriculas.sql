-- Opcional: passa o histórico das matrículas para hypertables do TimescaleDB, em blocos de um mês.
-- Não faz parte das migrações: a aplicação funciona da mesma forma com ou sem ele. Exige a extensão instalada no servidor
-- (shared_preload_libraries = 'timescaledb', com reinício do PostgreSQL) e uma cópia de segurança antes.
-- As tabelas ficam bloqueadas enquanto os dados são movidos: correr com a aplicação parada.
--   psql -U postgres -d tic_plan -v ON_ERROR_STOP=1 -f database/timescale_matriculas.sql
-- A retenção (Operacao:RetencaoMatriculasAnos) continua a ser feita pelo job da aplicação; não juntar add_retention_policy.

CREATE EXTENSION IF NOT EXISTS timescaledb;

SELECT create_hypertable('matriculas_d1', by_range('data', INTERVAL '1 month'), migrate_data => true, if_not_exists => true);
SELECT create_hypertable('matricula_registos', by_range('data', INTERVAL '1 month'), migrate_data => true, if_not_exists => true);
