function readFavoriteIds() {
    try {
        const value = JSON.parse(localStorage.getItem('favoriteProducts'));
        return Array.isArray(value) ? value.map(String) : [];
    } catch {
        return [];
    }
}

function writeFavoriteIds(ids) {
    localStorage.setItem('favoriteProducts', JSON.stringify(ids));
}

function favoriteElement(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined) node.textContent = text;
    return node;
}

function createFavoriteCard(product) {
    const card = favoriteElement('article', 'product-card');
    const imageBox = favoriteElement('div', 'product-image');
    const imageUrl = product.imageUrl || (Array.isArray(product.images) ? product.images[0] : null);

    if (imageUrl) {
        const image = favoriteElement('img');
        image.src = imageUrl;
        image.alt = product.name || 'Изображение товара';
        image.onerror = () => image.replaceWith(favoriteElement('span', 'product-placeholder', product.emoji || '🎁'));
        imageBox.appendChild(image);
    } else {
        imageBox.appendChild(favoriteElement('span', 'product-placeholder', product.emoji || '🎁'));
    }

    const removeButton = favoriteElement('button', 'favorite-button active', '♥');
    removeButton.type = 'button';
    removeButton.title = 'Убрать из избранного';
    removeButton.setAttribute('aria-label', removeButton.title);
    removeButton.addEventListener('click', () => {
        writeFavoriteIds(readFavoriteIds().filter(id => id !== String(product.id)));
        loadFavorites();
    });
    imageBox.appendChild(removeButton);
    card.appendChild(imageBox);

    const details = favoriteElement('div', 'product-details');
    details.appendChild(favoriteElement('div', 'product-category', product.category || 'Игрушки'));
    details.appendChild(favoriteElement('h2', 'product-name', product.name || 'Товар'));
    details.appendChild(favoriteElement('div', 'product-price', money(product.finalPrice ?? product.price)));

    const openLink = favoriteElement('a', 'favorite-open-link', 'Посмотреть товар');
    openLink.href = 'product.html?id=' + encodeURIComponent(product.id);
    details.appendChild(openLink);
    card.appendChild(details);
    return card;
}

async function loadFavorites() {
    const grid = document.getElementById('favoritesGrid');
    const message = document.getElementById('favoritesMessage');
    const count = document.getElementById('favoritesCount');
    const ids = readFavoriteIds();

    grid.replaceChildren();
    count.textContent = ids.length ? '(' + ids.length + ')' : '';

    if (!ids.length) {
        message.textContent = 'Пока здесь пусто. Нажмите на сердечко у товара в каталоге, чтобы добавить его сюда.';
        message.hidden = false;
        return;
    }

    message.textContent = 'Загружаем сохранённые товары...';
    message.hidden = false;

    const results = await Promise.allSettled(ids.map(id => api('/products/' + encodeURIComponent(id))));
    const products = results
        .filter(result => result.status === 'fulfilled' && result.value)
        .map(result => result.value);

    const failedCount = results.length - products.length;
    products.forEach(product => grid.appendChild(createFavoriteCard(product)));

    if (!products.length) {
        message.textContent = 'Не удалось загрузить сохранённые товары. Проверьте подключение к серверу и обновите страницу.';
    } else if (failedCount) {
        message.textContent = 'Показаны доступные товары. Некоторые товары больше недоступны.';
    } else {
        message.hidden = true;
    }
}

const favoriteRole = getRole();
const accountLink = document.getElementById('accountLink');
const cartLink = document.getElementById('cartLink');
if (accountLink) {
    accountLink.hidden = favoriteRole === 'guest';
    accountLink.href = favoriteRole === 'guest' ? 'login.html?mode=login' : 'account.html';
    if (favoriteRole !== 'guest') accountLink.textContent = '♙ ' + (localStorage.getItem('fullName') || 'Личный кабинет');
}
if (cartLink) cartLink.hidden = !['client', 'admin'].includes(favoriteRole);

loadFavorites().catch(error => {
    document.getElementById('favoritesMessage').textContent = error.message || 'Не удалось загрузить избранное.';
});
