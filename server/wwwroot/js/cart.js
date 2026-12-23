(() => {
    const $ = id => document.getElementById(id);
    const notice = (message, error = false) => { $('cartNotice').textContent = message; $('cartNotice').classList.toggle('error', error); };
    const price = value => money(Number(value || 0));
    const make = (tag, cls, value) => { const node = document.createElement(tag); if (cls) node.className = cls; if (value != null) node.textContent = value; return node; };
    let cart = null;

    async function loadPickupPoints() {
        const points = await api('/pickup-points');
        const select = $('pickupPoint');
        select.replaceChildren(new Option('Выберите пункт выдачи', ''));
        points.forEach(point => {
            const option = new Option(point.name + ' — ' + point.address, point.id);
            select.appendChild(option);
        });
    }

    function renderCart() {
        const host = $('cartItems');
        host.replaceChildren();
        const items = cart?.items || [];
        $('totalQuantity').textContent = cart?.totalQuantity ?? 0;
        $('cartTotal').textContent = price(cart?.total);
        $('clearCart').disabled = items.length === 0;
        $('createOrder').disabled = items.length === 0;
        if (!items.length) {
            host.appendChild(make('p', 'cart-empty', 'Корзина пока пуста. Вернитесь в каталог и добавьте товары.'));
            return;
        }
        items.forEach(item => {
            const row = make('article', 'cart-item');
            if (item.imageUrl) {
                const image = make('img', 'cart-product-image');
                image.src = item.imageUrl; image.alt = item.name;
                row.appendChild(image);
            } else row.appendChild(make('div', 'cart-product-placeholder', '🧸'));
            const info = make('div', 'cart-product-info');
            info.appendChild(make('h3', '', item.name));
            info.appendChild(make('p', 'cart-sku', 'Артикул: ' + item.sku));
            info.appendChild(make('p', 'cart-available', 'Доступно: ' + item.available));
            info.appendChild(make('b', 'cart-item-sum', price(item.sum)));
            row.appendChild(info);
            const controls = make('div', 'cart-controls');
            const quantity = make('input', 'quantity-input');
            quantity.type = 'number'; quantity.min = '1'; quantity.max = String(Math.max(1, item.available));
            quantity.value = String(item.quantity); quantity.setAttribute('aria-label', 'Количество');
            const save = make('button', 'quantity-save', 'Обновить');
            save.type = 'button';
            save.addEventListener('click', async () => {
                const value = Number(quantity.value);
                if (!Number.isInteger(value) || value < 1) { notice('Количество должно быть не меньше 1.', true); return; }
                try { cart = await api('/cart/items/' + item.productId, 'PUT', { quantity: value }); renderCart(); notice('Количество обновлено.'); }
                catch (error) { notice(error.message, true); }
            });
            const remove = make('button', 'remove-cart-item', 'Удалить');
            remove.type = 'button';
            remove.addEventListener('click', async () => {
                try { cart = await api('/cart/items/' + item.productId, 'DELETE'); renderCart(); notice('Товар удалён из корзины.'); }
                catch (error) { notice(error.message, true); }
            });
            controls.append(quantity, save, remove);
            row.appendChild(controls);
            host.appendChild(row);
        });
    }

    async function loadCart() {
        cart = await api('/cart');
        renderCart();
    }

    $('clearCart').addEventListener('click', async () => {
        if (!confirm('Удалить все товары из корзины?')) return;
        try { cart = await api('/cart', 'DELETE'); renderCart(); notice('Корзина очищена.'); }
        catch (error) { notice(error.message, true); }
    });

    $('createOrder').addEventListener('click', async () => {
        const pickupPointId = Number($('pickupPoint').value);
        if (!pickupPointId) { notice('Выберите пункт выдачи.', true); return; }
        if (!cart?.items?.length) { notice('Корзина пуста.', true); return; }
        const button = $('createOrder'); button.disabled = true;
        try {
            const order = await api('/orders', 'POST', { pickupPointId });
            await loadCart();
            notice('Заказ №' + order.id + ' успешно оформлен.');
        } catch (error) { notice(error.message, true); }
        finally { button.disabled = !(cart?.items?.length); }
    });

    $('logoutLink').addEventListener('click', event => { event.preventDefault(); logout(); });
    async function init() {
        if (!localStorage.getItem('token')) { location.href = 'login.html?mode=login'; return; }
        try { await Promise.all([loadCart(), loadPickupPoints()]); }
        catch (error) { notice(error.message, true); }
    }
    init();
})();
