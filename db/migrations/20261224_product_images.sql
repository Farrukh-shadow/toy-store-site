-- Выполнить один раз на существующей базе PostgreSQL.
BEGIN;
CREATE TABLE IF NOT EXISTS product_images (
    id SERIAL PRIMARY KEY,
    product_id INT NOT NULL REFERENCES products(id) ON DELETE CASCADE,
    image_url TEXT NOT NULL,
    sort_order INT NOT NULL DEFAULT 0,
    UNIQUE (product_id, image_url)
);
INSERT INTO product_images (product_id, image_url, sort_order)
SELECT id, image_url, 0 FROM products WHERE image_url IS NOT NULL
ON CONFLICT (product_id, image_url) DO NOTHING;
COMMIT;
