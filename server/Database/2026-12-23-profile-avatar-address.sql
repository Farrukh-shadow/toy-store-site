-- Run once against the PostgreSQL database used by ToyStore.Api.
-- Safe to re-run: columns are added only when they do not already exist.
ALTER TABLE users ADD COLUMN IF NOT EXISTS avatar_url varchar(500);
ALTER TABLE users ADD COLUMN IF NOT EXISTS address varchar(300);
ALTER TABLE users ADD COLUMN IF NOT EXISTS address_latitude numeric(10,7);
ALTER TABLE users ADD COLUMN IF NOT EXISTS address_longitude numeric(10,7);
