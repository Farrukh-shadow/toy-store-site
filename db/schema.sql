-- Схема базы данных интернет-магазина игрушек (PostgreSQL, 3НФ).
-- Приведена в точное соответствие дампу проекта и EF-модели
-- server/Models/ToyStoreContext.cs.
--
-- Запуск:
--   psql -U postgres -d toystore -f db/schema.sql
--
-- Скрипт идемпотентен: существующие таблицы не пересоздаются,
-- справочники дополняются недостающими записями.

BEGIN;

-- ---------------------------------------------------------------------------
-- Пользователи и роли
-- ---------------------------------------------------------------------------

CREATE TABLE IF NOT EXISTS roles (
    id   SERIAL PRIMARY KEY,
    name VARCHAR(30) UNIQUE NOT NULL
);

CREATE TABLE IF NOT EXISTS users (
    id            SERIAL PRIMARY KEY,
    email         VARCHAR(120) UNIQUE NOT NULL,
    password_hash TEXT NOT NULL,
    full_name     VARCHAR(120) NOT NULL,
    role_id       INT NOT NULL REFERENCES roles (id),
    created_at    TIMESTAMP DEFAULT now(),
    avatar_url    VARCHAR(500),
    address       VARCHAR(300),
    address_latitude  NUMERIC(10, 7),
    address_longitude NUMERIC(10, 7),
    wallet_balance NUMERIC(12, 2) NOT NULL DEFAULT 0,
    CONSTRAINT users_wallet_balance_nonnegative CHECK (wallet_balance >= 0)
);

-- Keep an existing users table compatible with the profile features.
ALTER TABLE users ADD COLUMN IF NOT EXISTS avatar_url VARCHAR(500);
ALTER TABLE users ADD COLUMN IF NOT EXISTS address VARCHAR(300);
ALTER TABLE users ADD COLUMN IF NOT EXISTS address_latitude NUMERIC(10, 7);
ALTER TABLE users ADD COLUMN IF NOT EXISTS address_longitude NUMERIC(10, 7);
ALTER TABLE users ADD COLUMN IF NOT EXISTS wallet_balance NUMERIC(12, 2) NOT NULL DEFAULT 0;

DO $
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'users_wallet_balance_nonnegative') THEN
        ALTER TABLE users ADD CONSTRAINT users_wallet_balance_nonnegative CHECK (wallet_balance >= 0);
    END IF;
END $;

-- ---------------------------------------------------------------------------
-- Каталог товаров
-- ---------------------------------------------------------------------------

CREATE TABLE IF NOT EXISTS categories (
    id   SERIAL PRIMARY KEY,
    name VARCHAR(100) UNIQUE NOT NULL
);

CREATE TABLE IF NOT EXISTS brands (
    id   SERIAL PRIMARY KEY,
    name VARCHAR(100) UNIQUE NOT NULL
);

CREATE TABLE IF NOT EXISTS age_groups (
    id   SERIAL PRIMARY KEY,
    name VARCHAR(30) UNIQUE NOT NULL
);

CREATE TABLE IF NOT EXISTS products (
    id               SERIAL PRIMARY KEY,
    sku              VARCHAR(20) UNIQUE NOT NULL,
    name             VARCHAR(200) NOT NULL,
    description      TEXT,
    image_url        TEXT,
    category_id      INT NOT NULL REFERENCES categories (id),
    brand_id         INT NOT NULL REFERENCES brands (id),
    age_group_id     INT REFERENCES age_groups (id),
    purchase_price   NUMERIC(10, 2) NOT NULL CHECK (purchase_price >= 0),
    retail_price     NUMERIC(10, 2) NOT NULL CHECK (retail_price >= 0),
    discount_percent INT NOT NULL DEFAULT 0 CHECK (discount_percent BETWEEN 0 AND 100)
);

CREATE TABLE IF NOT EXISTS product_images (
    id SERIAL PRIMARY KEY,
    product_id INT NOT NULL REFERENCES products (id) ON DELETE CASCADE,
    image_url TEXT NOT NULL,
    sort_order INT NOT NULL DEFAULT 0,
    UNIQUE (product_id, image_url)
);

CREATE TABLE IF NOT EXISTS product_attributes (
    id         SERIAL PRIMARY KEY,
    product_id INT NOT NULL REFERENCES products (id) ON DELETE CASCADE,
    name       VARCHAR(80) NOT NULL,
    value      VARCHAR(200) NOT NULL
);

CREATE TABLE IF NOT EXISTS warehouses (
    id               SERIAL PRIMARY KEY,
    name             VARCHAR(100) UNIQUE NOT NULL,
    region           VARCHAR(100),
    address          VARCHAR(200),
    manager_name     VARCHAR(100),
    phone            VARCHAR(30),
    capacity_pallets INT
);

CREATE TABLE IF NOT EXISTS stock (
    product_id   INT REFERENCES products (id) ON DELETE CASCADE,
    warehouse_id INT REFERENCES warehouses (id),
    quantity     INT NOT NULL CHECK (quantity >= 0),
    reserved     INT NOT NULL DEFAULT 0 CHECK (reserved >= 0),
    PRIMARY KEY (product_id, warehouse_id)
);

-- ---------------------------------------------------------------------------
-- Корзина, заказы, отзывы, избранное
-- ---------------------------------------------------------------------------

CREATE TABLE IF NOT EXISTS pickup_points (
    id      SERIAL PRIMARY KEY,
    name    VARCHAR(100) NOT NULL,
    address VARCHAR(200) NOT NULL,
    phone   VARCHAR(30)
);

CREATE TABLE IF NOT EXISTS cart_items (
    user_id    INT REFERENCES users (id) ON DELETE CASCADE,
    product_id INT REFERENCES products (id),
    quantity   INT NOT NULL CHECK (quantity > 0),
    PRIMARY KEY (user_id, product_id)
);

CREATE TABLE IF NOT EXISTS order_statuses (
    id   SERIAL PRIMARY KEY,
    name VARCHAR(30) UNIQUE NOT NULL
);

CREATE TABLE IF NOT EXISTS orders (
    id              SERIAL PRIMARY KEY,
    user_id         INT NOT NULL REFERENCES users (id),
    pickup_point_id INT REFERENCES pickup_points (id),
    status_id       INT NOT NULL REFERENCES order_statuses (id),
    created_at      TIMESTAMP DEFAULT now(),
    delivery_address VARCHAR(300),
    delivery_latitude NUMERIC(10, 7),
    delivery_longitude NUMERIC(10, 7)
);

-- Existing databases: keep pickup delivery optional and store home-delivery snapshot.
ALTER TABLE orders ALTER COLUMN pickup_point_id DROP NOT NULL;
ALTER TABLE orders ADD COLUMN IF NOT EXISTS delivery_address VARCHAR(300);
ALTER TABLE orders ADD COLUMN IF NOT EXISTS delivery_latitude NUMERIC(10, 7);
ALTER TABLE orders ADD COLUMN IF NOT EXISTS delivery_longitude NUMERIC(10, 7);

CREATE TABLE IF NOT EXISTS wallet_transactions (
    id          SERIAL PRIMARY KEY,
    user_id     INT NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    order_id    INT REFERENCES orders (id) ON DELETE SET NULL,
    type        VARCHAR(20) NOT NULL CHECK (type IN ('top_up', 'purchase', 'refund')),
    amount      NUMERIC(12, 2) NOT NULL CHECK (amount > 0),
    provider    VARCHAR(80),
    description VARCHAR(300),
    created_at  TIMESTAMP NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS ix_wallet_transactions_user_created
    ON wallet_transactions (user_id, created_at DESC);
CREATE TABLE IF NOT EXISTS order_items (
    order_id   INT REFERENCES orders (id) ON DELETE CASCADE,
    product_id INT REFERENCES products (id),
    quantity   INT NOT NULL CHECK (quantity > 0),
    price      NUMERIC(10, 2) NOT NULL,
    PRIMARY KEY (order_id, product_id)
);

CREATE TABLE IF NOT EXISTS favorites (
    user_id    INT REFERENCES users (id) ON DELETE CASCADE,
    product_id INT REFERENCES products (id) ON DELETE CASCADE,
    PRIMARY KEY (user_id, product_id)
);

CREATE TABLE IF NOT EXISTS reviews (
    id         SERIAL PRIMARY KEY,
    user_id    INT NOT NULL REFERENCES users (id),
    product_id INT NOT NULL REFERENCES products (id) ON DELETE CASCADE,
    rating     INT NOT NULL CHECK (rating BETWEEN 1 AND 5),
    text       TEXT,
    created_at TIMESTAMP DEFAULT now(),
    UNIQUE (user_id, product_id)
);

-- ---------------------------------------------------------------------------
-- Начальные данные справочников
-- ---------------------------------------------------------------------------

INSERT INTO roles (name)
VALUES ('client'), ('manager'), ('admin')
ON CONFLICT (name) DO NOTHING;

-- Статусы заказа. API опирается на имена:
--   «Новый»    — назначается автоматически при оформлении заказа;
--   «Отменён»  — снимает резерв со складов;
--   «Выдан»    — доставленный заказ, отменить нельзя.
INSERT INTO order_statuses (name)
VALUES ('Новый'), ('Собран'), ('Выдан'), ('Отменён')
ON CONFLICT (name) DO NOTHING;

-- Демонстрационные пункты выдачи: без них нельзя оформить заказ,
-- так как orders.pickup_point_id обязателен. Добавляются, только если таблица пуста.
INSERT INTO pickup_points (name, address, phone)
SELECT v.name, v.address, v.phone
FROM (VALUES
    ('Пункт выдачи «Центральный»', 'г. Москва, ул. Тверская, д. 1', '+7 (495) 000-00-01'),
    ('Пункт выдачи «Северный»',    'г. Москва, ул. Полярная, д. 10', '+7 (495) 000-00-02')
) AS v(name, address, phone)
WHERE NOT EXISTS (SELECT 1 FROM pickup_points);

-- ---------------------------------------------------------------------------
-- Как выдать первому пользователю роль администратора:
--
--   UPDATE users
--   SET role_id = (SELECT id FROM roles WHERE name = 'admin')
--   WHERE email = 'admin@example.com';
--
-- После изменения роли пользователь должен войти заново, чтобы получить
-- новый JWT-токен с обновлённой ролью.
-- ---------------------------------------------------------------------------

COMMIT;