# API админ-панели товаров (для интерфейса)

Все запросы: заголовок `Authorization: Bearer <token>` (токен из `/api/auth/login`).
Ошибки приходят как `{ "error": "текст" }` (400 неверные данные, 401 не вошёл, 403 нет прав, 404 не найдено, 409 конфликт).

## Тестовые аккаунты (создаются при запуске сервера в режиме Development)
| Роль | Email | Пароль |
|---|---|---|
| admin | admin@toystore.test | Admin123! |
| manager | manager@toystore.test | Manager123! |

Вход обычный: `POST /api/auth/login`. Регистрация (`/api/auth/register`) по-прежнему создаёт только роль `client`.
Логины и пароли можно поменять в `appsettings.Development.json`, секция `"Seed": { "AdminEmail", "AdminPassword", "ManagerEmail", "ManagerPassword" }`.

## Товары (только admin)

| Метод | Адрес | Что делает |
|---|---|---|
| GET | `/api/admin/products` | список товаров (все, в том числе без остатка) |
| GET | `/api/admin/products/{id}` | один товар полностью (для формы редактирования) |
| POST | `/api/admin/products` | добавить товар |
| PUT | `/api/admin/products/{id}` | изменить товар |
| DELETE | `/api/admin/products/{id}` | удалить товар |
| POST | `/api/admin/products/image` | загрузить изображение |
| GET | `/api/admin/warehouses` | список складов `[{id,name,region,address}]` |

Справочники для выпадающих списков (открытые): `GET /api/categories`, `/api/brands`, `/api/age-groups` -> `[{id,name}]`.

### GET /api/admin/products
Параметры (все необязательные): `search` (название или артикул), `categoryId`, `brandId`, `ageGroupId`,
`sort` = `name` | `sku` | `price_asc` | `price_desc` | `stock_asc` | `stock_desc` | `newest`, `page` (с 1), `pageSize` (до 100, по умолчанию 20).
```json
{ "total": 32, "page": 1, "pageSize": 20, "items": [
  { "id": 1, "sku": "TOY-1001", "name": "...", "imageUrl": null,
    "categoryId": 1, "category": "...", "brandId": 2, "brand": "...", "ageGroupId": 3, "ageGroup": "3-5 лет",
    "retailPrice": 2499.00, "purchasePrice": 1700.00, "discountPercent": 10, "finalPrice": 2249.10,
    "totalQuantity": 120, "reserved": 5 } ] }
```

### POST и PUT: тело запроса (ProductDto)
```json
{
  "sku": "TOY-2001",
  "name": "Конструктор Пожарная станция",
  "description": "Описание товара",
  "categoryId": 1,
  "brandId": 3,
  "ageGroupId": 2,
  "retailPrice": 2499.00,
  "purchasePrice": 1700.00,
  "discountPercent": 10,
  "imageUrl": "/images/products/uploads/3f2a....jpg",
  "attributes": [ { "name": "Материал", "value": "Пластик" }, { "name": "Деталей", "value": "320" } ],
  "stock": [ { "warehouseId": 1, "quantity": 40, "reserved": 0 }, { "warehouseId": 2, "quantity": 15 } ]
}
```
Правила:
- Обязательны: `sku` (до 20 символов, уникален, приводится к ВЕРХНЕМУ регистру), `name` (до 200), `categoryId`, `brandId`, цены (>= 0), `discountPercent` (0-100).
- Необязательны: `description`, `ageGroupId` (null = без возраста), `imageUrl`, `attributes`, `stock`.
- `imageUrl`: строка, начинающаяся с `/` или `http(s)://` (обычно значение из загрузки изображения).
- `attributes` и `stock` в **PUT**: если поле не передано (нет в JSON или `null`), оно остаётся без изменений; если передано (даже `[]`), заменяется целиком списком из запроса (лишние строки удаляются).
- `stock`: склад не должен повторяться, `quantity` >= 0, `reserved` от 0 до `quantity`.
- Ответ POST/PUT: сохранённый товар (как GET по id):
```json
{ "id": 33, "sku": "TOY-2001", "name": "...", "description": "...", "imageUrl": "/images/products/uploads/3f2a....jpg",
  "categoryId": 1, "category": "...", "brandId": 3, "brand": "...", "ageGroupId": 2, "ageGroup": "3-5 лет",
  "retailPrice": 2499.00, "purchasePrice": 1700.00, "discountPercent": 10, "finalPrice": 2249.10,
  "attributes": [ { "id": 7, "name": "Материал", "value": "Пластик" } ],
  "stock": [ { "warehouseId": 1, "warehouse": "Центральный (Москва)", "quantity": 40, "reserved": 0, "available": 40 } ] }
```

### DELETE /api/admin/products/{id}
Удаляет товар вместе с остатками, характеристиками, отзывами и избранным, убирает из корзин.
Если товар есть в заказах, ответ 409 `{ "error": "Нельзя удалить товар: он есть в заказах..." }` (тогда обнулите остаток).

## Как загрузить изображение
1. Отправить файл: `POST /api/admin/products/image`, тело `multipart/form-data`, поле **`file`** (JPG, PNG, WEBP, GIF, до 5 МБ).
2. Ответ: `{ "imageUrl": "/images/products/uploads/<имя>.jpg" }`.
3. Передать этот `imageUrl` в POST или PUT товара.
```js
async function uploadImage(file) {
  const fd = new FormData();
  fd.append('file', file);
  const r = await fetch(API_HOST + '/api/admin/products/image', {
    method: 'POST',
    headers: { 'Authorization': 'Bearer ' + localStorage.getItem('token'), 'ngrok-skip-browser-warning': '1' },
    body: fd            // Content-Type вручную НЕ ставить
  });
  const d = await r.json();
  if (!r.ok) throw new Error(d.error);
  return d.imageUrl;
}
// показ картинки: путь относительный, если сайт открыт не с самого сервера, добавь API_HOST
const imgSrc = url => url && url.startsWith('/') ? API_HOST + url : url;
```
Загруженный файл удаляется с сервера, когда товар удалён или картинка заменена.

## Остальное API
Авторизация, корзина, заказы, пункты выдачи, личный кабинет (`/api/account/...`), пользователи и роли (`/api/admin/users`, `/api/admin/roles`) описаны Ярославом: см. `docs/API.md`, `docs/API_ENDPOINTS.txt` и коллекцию Postman `docs/ToyStore.postman_collection.json`.
`reserved` в остатках это количество, зарезервированное под заказы (его меняет сервер при оформлении и отмене заказа); при ручной правке обычно оставляйте 0 или текущее значение.
