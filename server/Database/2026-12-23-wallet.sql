-- Демо-кошелёк SCP. Выполнить один раз в существующей БД toystore.
-- Не подключает банки и не обрабатывает реальные платежи.
BEGIN;

ALTER TABLE users
    ADD COLUMN IF NOT EXISTS wallet_balance NUMERIC(12, 2) NOT NULL DEFAULT 0;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conname = 'users_wallet_balance_nonnegative'
    ) THEN
        ALTER TABLE users
            ADD CONSTRAINT users_wallet_balance_nonnegative
            CHECK (wallet_balance >= 0);
    END IF;
END $$;

CREATE TABLE IF NOT EXISTS wallet_transactions (
    id          SERIAL PRIMARY KEY,
    user_id     INT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    order_id    INT REFERENCES orders(id) ON DELETE SET NULL,
    type        VARCHAR(20) NOT NULL CHECK (type IN ('top_up', 'purchase', 'refund')),
    amount      NUMERIC(12, 2) NOT NULL CHECK (amount > 0),
    provider    VARCHAR(80),
    description VARCHAR(300),
    created_at  TIMESTAMP NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS ix_wallet_transactions_user_created
    ON wallet_transactions(user_id, created_at DESC);

COMMIT;
