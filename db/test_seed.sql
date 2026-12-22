\encoding UTF8

INSERT INTO categories(name) VALUES ('Конструкторы') ON CONFLICT DO NOTHING;
INSERT INTO brands(name) VALUES ('LEGO') ON CONFLICT DO NOTHING;
INSERT INTO age_groups(name) VALUES ('6+') ON CONFLICT DO NOTHING;
INSERT INTO warehouses(name, region) VALUES ('Склад №1', 'Москва') ON CONFLICT DO NOTHING;

INSERT INTO products(sku, name, description, category_id, brand_id, age_group_id,
                     purchase_price, retail_price, discount_percent)
SELECT 'TOY-001', 'Конструктор Космос', 'Тестовый товар', c.id, b.id, a.id, 1500, 2999, 10
FROM categories c, brands b, age_groups a
WHERE c.name = 'Конструкторы' AND b.name = 'LEGO' AND a.name = '6+'
ON CONFLICT (sku) DO NOTHING;

INSERT INTO stock(product_id, warehouse_id, quantity, reserved)
SELECT p.id, w.id, 20, 0
FROM products p, warehouses w
WHERE p.sku = 'TOY-001' AND w.name = 'Склад №1'
ON CONFLICT DO NOTHING;

SELECT p.id, p.sku, p.name, s.quantity FROM products p JOIN stock s ON s.product_id = p.id;
