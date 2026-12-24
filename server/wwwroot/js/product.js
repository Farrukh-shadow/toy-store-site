const productId = Number(new URLSearchParams(location.search).get('id'));
const productPageEl = id => document.getElementById(id);

function pageElement(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined && text !== null) node.textContent = text;
    return node;
}

function getDemoProducts() {
    return Array.isArray(window.DEMO_PRODUCTS) ? window.DEMO_PRODUCTS : [];
}

function formatProductDate(value) {
    if (!value) return '';
    const date = new Date(value);
    if (Number.isNaN(date.getTime())) return String(value);
    return date.toLocaleDateString('ru-RU');
}

function setProductMessage(message) {
    const box = productPageEl('productMessage');
    box.textContent = message;
    box.hidden = false;
    productPageEl('productLayout').hidden = true;
}

function getProductImages(product) {
    if (Array.isArray(product.images) && product.images.length) {
        return product.images.filter(Boolean);
    }
    if (product.imageUrl) return [product.imageUrl];
    return [];
}

function renderGallery(product) {
    const thumbnails = productPageEl('productThumbnails');
    const mainBox = productPageEl('productMainImage');
    const images = getProductImages(product);

    thumbnails.replaceChildren();
    mainBox.replaceChildren();

    if (!images.length) {
        mainBox.appendChild(
            pageElement('div', 'product-image-placeholder', product.emoji || '🧸')
        );
        return;
    }

    function showImage(src, selectedButton) {
        mainBox.replaceChildren();
        const image = pageElement('img');
        image.src = src;
        image.alt = product.name || 'Изображение товара';
        image.onerror = () => {
            mainBox.replaceChildren(
                pageElement('div', 'product-image-placeholder', product.emoji || '🧸')
            );
        };
        mainBox.appendChild(image);

        thumbnails.querySelectorAll('.product-thumbnail').forEach(button => {
            button.classList.remove('active');
        });
        if (selectedButton) selectedButton.classList.add('active');
    }

    images.forEach((src, index) => {
        const button = pageElement('button', 'product-thumbnail');
        button.type = 'button';
        button.setAttribute('aria-label', `Фотография ${index + 1}`);

        const image = pageElement('img');
        image.src = src;
        image.alt = '';
        image.onerror = () => button.remove();
        button.appendChild(image);
        button.addEventListener('click', () => showImage(src, button));
        thumbnails.appendChild(button);

        if (index === 0) showImage(src, button);
    });
}

function renderAttributes(attributes) {
    const list = productPageEl('productAttributes');
    list.replaceChildren();

    if (!Array.isArray(attributes) || attributes.length === 0) {
        list.appendChild(pageElement('dd', '', 'Характеристики не указаны'));
        return;
    }

    attributes.forEach(item => {
        list.append(
            pageElement('dt', '', item.name || 'Характеристика'),
            pageElement('dd', '', item.value || 'Не указано')
        );
    });
}

function renderWarehouses(warehouses, totalAvailable) {
    const box = productPageEl('productWarehouses');
    box.replaceChildren();

    if (!Array.isArray(warehouses) || warehouses.length === 0) {
        box.appendChild(pageElement('p', 'muted-text', `Всего доступно: ${Number(totalAvailable || 0)} шт.`));
        return;
    }

    warehouses.forEach(item => {
        const row = pageElement('div', 'warehouse-row');
        row.append(
            pageElement('span', '', item.warehouse || item.name || 'Склад'),
            pageElement('span', '', `${Number(item.free ?? item.available ?? 0)} шт.`)
        );
        box.appendChild(row);
    });
}

function renderReviews(reviews, rating, reviewsCount) {
    const list = productPageEl('reviewsList');
    const summary = productPageEl('reviewsSummary');
    list.replaceChildren();

    summary.textContent = rating
        ? `★ ${Number(rating).toFixed(1)} · ${reviewsCount || reviews.length} отзывов`
        : 'Пока нет оценок';

    if (!Array.isArray(reviews) || reviews.length === 0) {
        list.appendChild(pageElement('p', 'muted-text', 'Пока нет отзывов. Будьте первым, кто поделится впечатлением!'));
    } else {
        reviews.forEach(review => {
            const card = pageElement('article', 'review-card');
            const header = pageElement('div', 'review-card-header');
            header.append(
                pageElement('span', 'review-author', review.author || 'Покупатель'),
                pageElement('span', 'review-rating', `★ ${Number(review.rating || 0).toFixed(0)}/5`)
            );
            card.append(
                header,
                pageElement('p', 'review-text', review.text || 'Отзыв без текста'),
                pageElement('div', 'review-date', formatProductDate(review.createdAt))
            );
            list.appendChild(card);
        });
    }

    const role = typeof getRole === 'function'
        ? getRole()
        : (localStorage.getItem('role') || 'guest');
    const canReview = ['client', 'admin'].includes(role);
    productPageEl('reviewLoginLink').hidden = role !== 'guest';
    productPageEl('productReviewForm').hidden = !canReview;
    productPageEl('reviewFormHint').hidden = canReview;
    if (role === 'manager') {
        productPageEl('reviewFormHint').textContent = 'Отзывы могут оставлять покупатели.';
    } else if (role === 'guest') {
        productPageEl('reviewFormHint').textContent = 'Войдите в аккаунт, чтобы оставить отзыв о товаре.';
    }
}

function renderSimilar(products, currentProduct) {
    const box = productPageEl('similarProducts');
    box.replaceChildren();

    const relatedIds = Array.isArray(currentProduct.relatedIds)
        ? currentProduct.relatedIds.map(Number)
        : [];

    let related = products.filter(item => Number(item.id) !== Number(currentProduct.id));

    if (relatedIds.length) {
        related.sort((a, b) => {
            const aIndex = relatedIds.indexOf(Number(a.id));
            const bIndex = relatedIds.indexOf(Number(b.id));
            return (aIndex < 0 ? 999 : aIndex) - (bIndex < 0 ? 999 : bIndex);
        });
    } else if (currentProduct.category) {
        const sameCategory = related.filter(item => item.category === currentProduct.category);
        if (sameCategory.length) related = sameCategory.concat(related.filter(item => item.category !== currentProduct.category));
    }

    related.slice(0, 4).forEach(item => {
        const link = pageElement('a', 'similar-card');
        link.href = `product.html?id=${encodeURIComponent(item.id)}`;

        const imageBox = pageElement('div', 'similar-card-image');
        const src = item.imageUrl || (Array.isArray(item.images) ? item.images[0] : null);

        if (src) {
            const image = pageElement('img');
            image.src = src;
            image.alt = item.name || 'Похожий товар';
            image.onerror = () => image.replaceWith(pageElement('span', 'similar-card-placeholder', item.emoji || '🎁'));
            imageBox.appendChild(image);
        } else {
            imageBox.appendChild(pageElement('span', 'similar-card-placeholder', item.emoji || '🎁'));
        }

        link.append(
            imageBox,
            pageElement('p', 'similar-card-name', item.name || 'Товар'),
            pageElement('div', 'similar-card-price', money(item.finalPrice ?? item.price))
        );
        box.appendChild(link);
    });

    if (!box.children.length) {
        box.appendChild(pageElement('p', 'muted-text', 'Похожие товары пока не найдены.'));
    }
}

function renderProduct(product, similarProducts) {
    productPageEl('productMessage').hidden = true;
    productPageEl('productLayout').hidden = false;

    productPageEl('productCategory').textContent = product.category || 'Игрушки';
    productPageEl('productTitle').textContent = product.name || 'Товар';
    productPageEl('productMeta').textContent = [product.brand, product.sku, product.ageGroup].filter(Boolean).join(' · ');
    productPageEl('productPrice').textContent = money(product.finalPrice ?? product.price);

    const hasDiscount = Number(product.discountPercent) > 0;
    productPageEl('productOldPrice').hidden = !hasDiscount;
    productPageEl('productDiscount').hidden = !hasDiscount;
    if (hasDiscount) {
        productPageEl('productOldPrice').textContent = money(product.price);
        productPageEl('productDiscount').textContent = `-${product.discountPercent}%`;
    }

    const available = Number(product.available || 0);
    const stock = productPageEl('productStock');
    stock.textContent = available > 0 ? `В наличии: ${available} шт.` : 'Нет в наличии';
    stock.classList.toggle('out', available <= 0);

    productPageEl('productDescription').textContent = product.description || 'Описание отсутствует.';

    renderGallery(product);
    renderAttributes(product.attributes);
    renderWarehouses(product.warehouses, available);
    renderReviews(product.reviews || [], product.rating, product.reviewsCount);
    renderSimilar(similarProducts, product);

    const role = typeof getRole === 'function'
        ? getRole()
        : (localStorage.getItem('role') || 'guest');
    const canAddToCart = ['client', 'admin'].includes(role);
    productPageEl('addToCartButton').hidden = !canAddToCart;
    productPageEl('loginToBuy').hidden = true;

    productPageEl('addToCartButton').disabled = available <= 0;
}

async function loadProductPage() {
    if (!Number.isInteger(productId) || productId <= 0) {
        setProductMessage('Не указан корректный номер товара. Вернитесь в каталог и выберите товар.');
        return;
    }

    let product;
    let similarProducts = getDemoProducts();

    try {
        product = await api(`/products/${productId}`);

        try {
            const list = await api('/products?page=1&pageSize=50');
            similarProducts = list.items || similarProducts;
        } catch (error) {
            // Если список недоступен, используем демонстрационные товары для блока похожих.
        }
    } catch (error) {
        product = getDemoProducts().find(item => Number(item.id) === productId);
        if (!product) {
            setProductMessage('Товар не найден. Вернитесь в каталог и выберите другой товар.');
            return;
        }
    }

    renderProduct(product, similarProducts);
}

async function addCurrentProductToCart() {
    const button = productPageEl('addToCartButton');
    const message = productPageEl('cartMessage');
    button.disabled = true;
    message.textContent = '';

    try {
        await api('/cart/items', 'POST', {
            productId,
            quantity: 1
        });
        message.textContent = 'Товар добавлен в корзину.';
    } catch (error) {
        message.textContent = error.message || 'Не удалось добавить товар в корзину.';
    } finally {
        button.disabled = false;
    }
}

function updateProductHeader() {
    const role = getRole();
    const account = productPageEl('accountLink');
    const cart = productPageEl('cartLink');
    const managerOrders = productPageEl('managerOrdersLink');
    const adminPanel = productPageEl('adminPanelLink');

    if (account) {
        account.hidden = role === 'guest';
        account.textContent = role === 'guest'
            ? '♙ Войти'
            : '♙ ' + (localStorage.getItem('fullName') || 'Личный кабинет');
        account.href = role === 'guest' ? 'login.html?mode=login' : 'account.html';
    }
    if (cart) {
        cart.hidden = !['client', 'admin'].includes(role);
        cart.textContent = '🛒 Корзина';
        cart.href = 'cart.html';
    }
    if (managerOrders) managerOrders.hidden = role !== 'manager';
    if (adminPanel) adminPanel.hidden = role !== 'admin';
}

updateProductHeader();
productPageEl('addToCartButton').addEventListener('click', addCurrentProductToCart);

productPageEl('productReviewForm').addEventListener('submit', async event => {
    event.preventDefault();

    const submit = productPageEl('productReviewSubmit');
    const message = productPageEl('productReviewMessage');
    submit.disabled = true;
    message.textContent = '';

    try {
        await api('/account/reviews', 'POST', {
            productId,
            rating: Number(productPageEl('productReviewRating').value),
            text: productPageEl('productReviewText').value.trim()
        });

        productPageEl('productReviewForm').reset();
        message.textContent = 'Спасибо! Ваш отзыв опубликован.';
        await loadProductPage();
    } catch (error) {
        message.textContent = error.message || 'Не удалось опубликовать отзыв.';
    } finally {
        submit.disabled = false;
    }
});

loadProductPage();
