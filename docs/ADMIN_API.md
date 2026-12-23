# API администратора: товары, заказы (для интерфейса)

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

## Заказы (администратор)

Просмотр заказов: `GET /api/orders` (manager и admin видят все заказы; параметры `status`, `userId`, `page`, `pageSize`), один заказ: `GET /api/orders/{id}`.
В объекте заказа есть поле `customer` (`{ id, fullName, email }`), чтобы менеджер и админ видели, чей это заказ.

| Метод | Адрес | Кто | Что делает |
|---|---|---|---|
| PUT | `/api/orders/{id}/status` | admin | сменить статус: `{ "statusId": 2 }` или `{ "status": "Собран" }` |
| POST | `/api/admin/orders` | admin | создать заказ от имени пользователя |
| PUT | `/api/admin/orders/{id}` | admin | изменить адрес/пункт доставки и/или состав заказа |
| DELETE | `/api/admin/orders/{id}` | admin | удалить заказ (204) |

Создание заказа для пользователя: `POST /api/admin/orders`.
Для доставки домой передайте `pickupPointId: null`: сервер возьмёт сохранённый адрес выбранного клиента.

```json
{ "userId": 3, "pickupPointId": null, "items": [ { "productId": 5, "quantity": 2 }, { "productId": 9, "quantity": 1 } ] }
```

Ответ 201: `{ "id": 17 }` (полный заказ: `GET /api/orders/17`). Ошибки: 400 (нет пользователя, пункта/адреса, товаров, неверное количество), 409 (не хватает товара на складах).

Для изменения доставки передайте `pickupPointId` или `deliveryAddress` вместе с координатами (если они известны). Для редактирования состава передайте `items`; сервер пересчитает резервы и сохранит исходную цену каждой позиции согласно текущим ценам каталога. Нельзя менять состав отменённого или выданного заказа.

Что происходит с остатками:
- заказ создан (статус «Новый»): товар резервируется (`reserved` растёт, `available = quantity - reserved` падает);
- «Отменён» или удаление невыданного заказа: резерв возвращается;
- «Выдан»: товар уходит со склада (`quantity` и `reserved` уменьшаются); после этого статус менять и отменять заказ нельзя.

## Пользователи (только admin)

| Метод | Адрес | Что делает |
|---|---|---|
| GET | `/api/admin/users` | список с фильтром по имени/email и роли; включает аватар и адрес |
| GET | `/api/admin/users/{id}` | подробности пользователя |
| POST | `/api/admin/users` | создать пользователя |
| PUT | `/api/admin/users/{id}` | изменить имя, email, роль и адрес |
| PUT | `/api/admin/users/{id}/role` | назначить роль |
| DELETE | `/api/admin/users/{id}` | удалить пользователя и его связанные данные |

Создание: `{ "email": "client@example.com", "fullName": "Имя Фамилия", "password": "пароль от 6 символов", "roleId": 1 }`.
Редактирование: `{ "email": "client@example.com", "fullName": "Новое имя", "roleId": 1, "address": "Домашний адрес" }`.
Нельзя удалить собственную учётную запись или последнего администратора. При удалении пользователя заказы, корзина и отзывы удаляются; резервы незавершённых заказов возвращаются в остатки.

## Пункты выдачи (только admin для изменений)

- `GET /api/pickup-points` — открытый список.
- `POST /api/pickup-points`, `PUT /api/pickup-points/{id}`, `DELETE /api/pickup-points/{id}` — создать, изменить и удалить пункт выдачи. Пункт нельзя удалить, если он используется в заказах.

## Покупки (личный кабинет)
`GET /api/account/purchases` (нужен токен): товары из заказов со статусом «Выдан», новые сверху.
```json
[ { "orderId": 4, "date": "2026-12-20T14:03:11", "productId": 5, "sku": "TOY-1005", "productName": "...",
    "imageUrl": null, "quantity": 2, "price": 1349.10, "sum": 2698.20, "reviewed": false } ]
```
`reviewed: false` означает, что можно предложить «Оставить отзыв» (`POST /api/account/reviews`).

## Права ролей (по заданию)
| Действие | Гость | Клиент | Менеджер | Админ |
|---|---|---|---|---|
| Просмотр каталога (поиск, фильтры, сортировка) | да | да | да | да |
| Корзина, оформление заказа, личный кабинет | нет | да | нет | да |
| Просмотр заказов других пользователей | нет | нет | да | да |
| Товары: добавление, изменение, удаление и изображения | нет | нет | нет | да |
| Заказы: создание, изменение, удаление и статусы | нет | нет | нет | да |
| Пункты выдачи: добавление, изменение, удаление | нет | нет | нет | да |
| Пользователи: создание, изменение, удаление и роли | нет | нет | нет | да |

Остальное API (авторизация, корзина, личный кабинет `/api/account/...`, пользователи и роли `/api/admin/users`, `/api/admin/roles`) описано в `docs/API.md`, `docs/API_ENDPOINTS.txt` и коллекции Postman `docs/ToyStore.postman_collection.json`.


## SCP Wallet — учёт демо-оплаты

При оформлении заказа через клиентскую корзину или при создании заказа администратором от имени пользователя сервер списывает итоговую сумму с внутреннего SCP-баланса этого пользователя. Если средств недостаточно, заказ не создаётся. При отмене заказа клиентом или администратором сумма возвращается на баланс; удаление оплаченного заказа администратором также выполняет возврат, кроме уже выданных заказов.

Пополнения доступны только в режиме демонстрации через `POST /api/wallet/top-up`. Это не банковская интеграция: выбранный банк записывается для истории, реальные средства не переводятся и данные настоящей карты не нужны.
