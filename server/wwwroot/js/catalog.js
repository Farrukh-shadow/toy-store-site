
const PAGE_SIZE = 12;
let currentPage = 1;
let categories = [];
let currentProducts = [];

const demoCategories = [
    { id: 1, name: 'Мягкие игрушки' },
    { id: 2, name: 'Конструкторы' },
    { id: 3, name: 'Машинки' },
    { id: 4, name: 'Куклы' },
    { id: 5, name: 'Развивающие игрушки' },
    { id: 6, name: 'Настольные игры' }
];

// Только демонстрационные товары для проверки дизайна.
// При доступном API они заменяются реальными товарами.
const demoProducts = window.DEMO_PRODUCTS || [];

// NO_DUP_DOLLAR

// NO_DUP_MONEY

function makeElement(tag, className, text) {
    const element = document.createElement(tag);

    if (className) element.className = className;
    if (text !== undefined) element.textContent = text;

    return element;
}

// Шапка в зависимости от роли пользователя

function updateHeader() {
    const logoutLink = $('logoutLink');
    if (logoutLink) {
        logoutLink.hidden = (localStorage.getItem('role') || 'guest') === 'guest';
        logoutLink.onclick = event => { event.preventDefault(); logout(); };
    }

    const role = localStorage.getItem('role') || 'guest';

    const account = $('accountLink');
    const cart = $('cartLink');
    const managerCart = $('managerCartLink');

    if (role === 'guest') {
        account.textContent = '♙ Войти';
        account.href = 'login.html';

        cart.textContent = '🛒 Корзина';
        cart.href = 'login.html';
    } else {
        account.textContent = '♙ ' +
            (localStorage.getItem('fullName') || 'Аккаунт');

        account.href = 'account.html';
    }

    if (managerCart) managerCart.hidden = role !== 'manager';

    if (role === 'manager') {
        cart.textContent = 'Заказы';
        cart.href = 'manager-orders.html';
    }

    if (role === 'admin') {
        cart.textContent = 'Админ-панель';
        cart.href = 'admin.html';
    }
}

// Иконки категорий

function categoryEmoji(name) {
    const value = name.toLowerCase();

    if (value.includes('мягк')) return '🧸';
    if (value.includes('конструкт')) return '🧩';
    if (value.includes('машин')) return '🚗';
    if (value.includes('кукл')) return '🎎';
    if (value.includes('игр')) return '🎲';
    if (value.includes('развив')) return '🧠';

    return '🎁';
}

// Загрузка категорий

async function loadCategories() {
    try {
        categories = await api('/categories');
    } catch (error) {
        categories = demoCategories;
    }

    const grid = $('categoryGrid');
    const select = $('categoryFilter');

    grid.replaceChildren();

    categories.forEach(category => {
        const button = makeElement('button', 'category-card');

        button.type = 'button';

        button.appendChild(
            makeElement('span', 'category-icon',
                categoryEmoji(category.name))
        );

        button.appendChild(
            makeElement('span', 'category-name', category.name)
        );

        button.addEventListener('click', () => {
            select.value = category.id;
            currentPage = 1;
            loadProducts();
            document.getElementById('catalog').scrollIntoView({
                behavior: 'smooth'
            });
        });

        grid.appendChild(button);

        const option = makeElement(
            'option',
            '',
            category.name
        );

        option.value = category.id;
        select.appendChild(option);
    });
}

// Загрузка брендов

async function loadBrands() {
    const select = $('brandFilter');

    try {
        const brands = await api('/brands');

        brands.forEach(brand => {
            const option = makeElement('option', '', brand.name);
            option.value = brand.id;
            select.appendChild(option);
        });

    } catch (error) {
        // Список брендов недоступен без сервера.
    }
}

// Создание карточки товара

function createProductCard(product) {
    const card = makeElement('article', 'product-card');
    card.tabIndex = 0;
    card.setAttribute('role', 'link');
    const openProduct = () => { location.href = 'product.html?id=' + encodeURIComponent(product.id); };
    card.addEventListener('click', event => {
        if (!event.target.closest('button')) openProduct();
    });
    card.addEventListener('keydown', event => {
        if (event.key === 'Enter' && !event.target.closest('button')) openProduct();
    });

    const imageBox = makeElement('div', 'product-image');

    const cardImageUrl = product.imageUrl || (Array.isArray(product.images) ? product.images[0] : null);

    if (cardImageUrl) {
        const image = makeElement('img');

        image.src = cardImageUrl;
        image.alt = product.name;

        image.onerror = () => {
            image.replaceWith(
                makeElement('span', 'product-placeholder', '🧸')
            );
        };

        imageBox.appendChild(image);
    } else {
        imageBox.appendChild(
            makeElement(
                'span',
                'product-placeholder',
                product.emoji || '🎁'
            )
        );
    }

    if (product.discountPercent > 0) {
        imageBox.appendChild(
            makeElement(
                'span',
                'discount-label',
                '-' + product.discountPercent + '%'
            )
        );
    }

    card.appendChild(imageBox);

    const details = makeElement('div', 'product-details');

    details.appendChild(
        makeElement('div', 'product-category',
            product.category || 'Игрушки')
    );

    details.appendChild(
        makeElement('h3', 'product-name', product.name)
    );

    const price = makeElement('div', 'product-price');

    if (product.discountPercent > 0) {
        price.appendChild(
            makeElement(
                'span',
                'old-price',
                money(product.price)
            )
        );
    }

    price.appendChild(
        makeElement(
            'span',
            '',
            money(product.finalPrice ?? product.price)
        )
    );

    details.appendChild(price);

    const stock = makeElement(
        'div',
        product.available > 0
            ? 'product-stock'
            : 'product-stock out',
        product.available > 0
            ? 'В наличии: ' + product.available
            : 'Нет в наличии'
    );

    details.appendChild(stock);

    details.appendChild(
        makeElement(
            'div',
            'product-rating',
            product.rating
                ? '★ ' + Number(product.rating).toFixed(1) +
                  ' (' + (product.reviewsCount || 0) + ')'
                : 'Нет оценок'
        )
    );

    card.appendChild(details);

    const addButton = makeElement('button', 'add-to-cart-button',
        product.available > 0 ? 'Добавить в корзину' : 'Нет в наличии');
    addButton.type = 'button';
    addButton.disabled = !(Number(product.available) > 0);
    addButton.addEventListener('click', async event => {
        event.preventDefault();
        event.stopPropagation();
        if (!localStorage.getItem('token')) {
            location.href = 'login.html?mode=login';
            return;
        }
        addButton.disabled = true;
        const oldText = addButton.textContent;
        addButton.textContent = 'Добавляем…';
        try {
            await api('/cart/items', 'POST', { productId: Number(product.id), quantity: 1 });
            addButton.textContent = 'Добавлено ✓';
            addButton.classList.add('added');
            setTimeout(() => {
                addButton.textContent = oldText;
                addButton.classList.remove('added');
                addButton.disabled = false;
            }, 1600);
        } catch (error) {
            addButton.textContent = oldText;
            addButton.disabled = false;
            alert(error.message || 'Не удалось добавить товар в корзину');
        }
    });
    details.appendChild(addButton);

    return card;
}

// Отрисовка товаров

function renderProducts(products) {
    const grid = $('productGrid');

    grid.replaceChildren();

    if (!products.length) {
        grid.textContent = 'Товары не найдены.';
        return;
    }

    products.forEach(product => {
        grid.appendChild(createProductCard(product));
    });
}

// Фильтрация демонстрационных товаров

function filterDemoProducts() {
    let result = [...demoProducts];

    const search = $('search').value.toLowerCase().trim();
    const category = $('categoryFilter').value;
    const brand = $('brandFilter').value;
    const sort = $('sort').value;

    if (search) {
        result = result.filter(product =>
            product.name.toLowerCase().includes(search) ||
            product.brand.toLowerCase().includes(search)
        );
    }

    if (category) {
        const selected = categories.find(
            item => String(item.id) === String(category)
        );

        if (selected) {
            result = result.filter(
                p => p.category === selected.name
            );
        }
    }

    if (brand) {
        // Для демо можно будет добавить фильтрацию по брендам.
    }

    if ($('stock').checked) {
        result = result.filter(product => product.available > 0);
    }

    if (sort === 'price_asc') {
        result.sort((a, b) => a.finalPrice - b.finalPrice);
    }

    if (sort === 'price_desc') {
        result.sort((a, b) => b.finalPrice - a.finalPrice);
    }

    if (sort === 'name') {
        result.sort((a, b) => a.name.localeCompare(b.name, 'ru'));
    }

    if (sort === 'discount') {
        result.sort((a, b) =>
            b.discountPercent - a.discountPercent
        );
    }

    return result;
}

// Обновление пагинации

function renderPagination(total) {
    const pager = $('pager');
    pager.replaceChildren();

    const pages = Math.max(1, Math.ceil(total / PAGE_SIZE));

    const previous = makeElement('button', '', '← Назад');
    previous.disabled = currentPage <= 1;

    previous.onclick = () => {
        currentPage--;
        loadProducts();
    };

    const next = makeElement('button', '', 'Вперёд →');
    next.disabled = currentPage >= pages;

    next.onclick = () => {
        currentPage++;
        loadProducts();
    };

    pager.append(
        previous,
        makeElement(
            'span',
            '',
            `Страница ${currentPage} из ${pages}`
        ),
        next
    );
}

// Главная загрузка каталога

async function loadProducts() {
    const grid = $('productGrid');
    grid.textContent = 'Загружаем товары...';

    const params = new URLSearchParams({
        page: String(currentPage),
        pageSize: String(PAGE_SIZE),
        sort: $('sort').value
    });

    if ($('search').value.trim()) {
        params.set('search', $('search').value.trim());
    }

    if ($('categoryFilter').value) {
        params.set('categoryId', $('categoryFilter').value);
    }

    if ($('brandFilter').value) {
        params.set('brandId', $('brandFilter').value);
    }

    if ($('stock').checked) {
        params.set('inStockOnly', 'true');
    }

    try {
        const result = await api('/products?' + params.toString());

        currentProducts = result.items || [];

        $('catalogInfo').textContent =
            'Найдено товаров: ' + result.total;

        renderProducts(currentProducts);
        renderPagination(result.total);

    } catch (error) {
        // Демо-данные только при ?demo=1, иначе показываем настоящую ошибку сервера
        if (!new URLSearchParams(location.search).has('demo')) {
            currentProducts = [];
            $('catalogInfo').textContent = 'Не удалось загрузить товары';
            grid.textContent = 'Ошибка: ' + error.message;
            renderPagination(0);
            return;
        }


        const result = filterDemoProducts();

        currentProducts = result;

        $('catalogInfo').textContent =
            'Демонстрационный режим: сервер временно недоступен';

        renderProducts(result);
        renderPagination(result.length);
    }
}

// События интерфейса

function initializeCatalog() {
    updateHeader();

    loadCategories();
    loadBrands();

    let searchTimer;

    $('search').addEventListener('input', () => {
        clearTimeout(searchTimer);

        searchTimer = setTimeout(() => {
            currentPage = 1;
            loadProducts();
        }, 400);
    });

    $('searchForm').addEventListener('submit', event => {
        event.preventDefault();
        currentPage = 1;
        loadProducts();
    });

    ['categoryFilter', 'brandFilter', 'sort', 'stock']
        .forEach(id => {
            $(id).addEventListener('change', () => {
                currentPage = 1;
                loadProducts();
            });
        });

    loadProducts();
}

initializeCatalog();
