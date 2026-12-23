-- Run once on an existing ToyStore PostgreSQL database.
-- Orders can now be sent to a customer's saved home address instead of a pickup point.
BEGIN;
ALTER TABLE orders ALTER COLUMN pickup_point_id DROP NOT NULL;
ALTER TABLE orders ADD COLUMN IF NOT EXISTS delivery_address VARCHAR(300);
ALTER TABLE orders ADD COLUMN IF NOT EXISTS delivery_latitude NUMERIC(10,7);
ALTER TABLE orders ADD COLUMN IF NOT EXISTS delivery_longitude NUMERIC(10,7);
COMMIT;
