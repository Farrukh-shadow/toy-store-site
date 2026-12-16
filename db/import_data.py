"""Импорт и нормализация данных заказчика в PostgreSQL.
Запуск:  python import_data.py [путь_к_xlsx]
Нужно:   pip install openpyxl psycopg2-binary
Скрипт можно запускать повторно: дубли не создаются."""
import os, re, sys, getpass
from openpyxl import load_workbook
import psycopg2

XLSX = sys.argv[1] if len(sys.argv) > 1 else "toy_store_inventory_catalog.xlsx"
DB = dict(host=os.getenv("PGHOST", "localhost"), port=os.getenv("PGPORT", "5432"),
          dbname=os.getenv("PGDATABASE", "toystore"), user=os.getenv("PGUSER", "postgres"),
          password=os.getenv("PGPASSWORD") or getpass.getpass("Пароль postgres: "))

def clean(v):
    """Убирает лишние пробелы; пустое -> None."""
    if v is None: return None
    s = re.sub(r"\s+", " ", str(v)).strip()
    return s or None

def num(v, default=0):
    try: return float(v)
    except (TypeError, ValueError): return default

wb = load_workbook(XLSX, data_only=True)

# --- склады (лист «Склады и справочники», заголовок в 4-й строке) ---
warehouses = []
for r in wb["Склады и справочники"].iter_rows(min_row=5, values_only=True):
    name = clean(r[0])
    if not name or name.upper().startswith("ИТОГО"): continue
    warehouses.append((name, clean(r[1]), clean(r[2]), clean(r[3]), clean(r[4]),
                       int(num(r[5])) or None))

# --- товары и остатки (лист «Каталог и остатки», заголовок в 4-й строке) ---
rows, skipped = [], 0
for r in wb["Каталог и остатки"].iter_rows(min_row=5, values_only=True):
    sku, name, cat, brand, age, wh = (clean(r[i]) for i in range(6))
    if not (sku and name and cat and brand and wh):   # пустые и итоговые строки
        skipped += 1; continue
    rows.append(dict(sku=sku.upper(), name=name, cat=cat, brand=brand, age=age, wh=wh,
                     buy=num(r[6]), sell=num(r[7]), qty=max(int(num(r[8])), 0),
                     res=max(int(num(r[9])), 0)))
# проверка: у одного SKU поля должны совпадать на всех складах (берём первую строку)
first, conflicts = {}, []
for x in rows:
    f = first.setdefault(x["sku"], x)
    for k, title in (("name", "название"), ("cat", "категория"), ("brand", "бренд"),
                     ("age", "возраст"), ("buy", "закупочная цена"), ("sell", "розничная цена")):
        if f[k] != x[k]:
            conflicts.append(f"{x['sku']}: {title} «{f[k]}» (склад {f['wh']}) ≠ «{x[k]}» (склад {x['wh']})")
# резерв не может быть больше остатка
for x in rows: x["res"] = min(x["res"], x["qty"])

try:
    conn = psycopg2.connect(**DB)
except UnicodeDecodeError:
    sys.exit("Не удалось подключиться: неверный пароль или нет базы toystore.")
try:
    with conn, conn.cursor() as cur:        # одна транзакция: или всё, или ничего
        def dict_id(table, name):
            cur.execute(f"INSERT INTO {table}(name) VALUES (%s) ON CONFLICT (name) DO NOTHING", (name,))
            cur.execute(f"SELECT id FROM {table} WHERE name=%s", (name,))
            return cur.fetchone()[0]

        wh_id = {}
        for name, region, addr, mgr, phone, cap in warehouses:
            cur.execute("""INSERT INTO warehouses(name,region,address,manager_name,phone,capacity_pallets)
                           VALUES (%s,%s,%s,%s,%s,%s)
                           ON CONFLICT (name) DO UPDATE SET region=EXCLUDED.region, address=EXCLUDED.address,
                           manager_name=EXCLUDED.manager_name, phone=EXCLUDED.phone,
                           capacity_pallets=EXCLUDED.capacity_pallets RETURNING id""",
                        (name, region, addr, mgr, phone, cap))
            wh_id[name] = cur.fetchone()[0]

        prod_id = {}
        for x in rows:
            if x["wh"] not in wh_id:
                raise ValueError(f"Склад «{x['wh']}» не найден в справочнике (SKU {x['sku']})")
            if x["sku"] not in prod_id:     # товар создаём один раз, остатки — по складам
                cur.execute("""INSERT INTO products(sku,name,category_id,brand_id,age_group_id,purchase_price,retail_price)
                               VALUES (%s,%s,%s,%s,%s,%s,%s)
                               ON CONFLICT (sku) DO UPDATE SET name=EXCLUDED.name, category_id=EXCLUDED.category_id,
                               brand_id=EXCLUDED.brand_id, age_group_id=EXCLUDED.age_group_id,
                               purchase_price=EXCLUDED.purchase_price, retail_price=EXCLUDED.retail_price
                               RETURNING id""",
                            (x["sku"], x["name"], dict_id("categories", x["cat"]), dict_id("brands", x["brand"]),
                             dict_id("age_groups", x["age"]) if x["age"] else None, x["buy"], x["sell"]))
                prod_id[x["sku"]] = cur.fetchone()[0]
            cur.execute("""INSERT INTO stock(product_id,warehouse_id,quantity,reserved) VALUES (%s,%s,%s,%s)
                           ON CONFLICT (product_id,warehouse_id) DO UPDATE
                           SET quantity=EXCLUDED.quantity, reserved=EXCLUDED.reserved""",
                        (prod_id[x["sku"]], wh_id[x["wh"]], x["qty"], x["res"]))
    print(f"Готово: складов {len(warehouses)}, товаров {len(prod_id)}, "
          f"записей остатков {len(rows)}, пропущено пустых/итоговых строк {skipped}")
    if conflicts:
        print(f"ВНИМАНИЕ: {len(conflicts)} расхождений в данных, использовано значение из первой строки SKU:")
        print("\n".join("  - " + c for c in conflicts))
except Exception as e:
    print("ОШИБКА, ничего не загружено:", e); sys.exit(1)
finally:
    conn.close()
