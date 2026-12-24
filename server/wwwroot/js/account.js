(() => {
    const $ = id => document.getElementById(id);
    const notice = (message, error = false) => { $('accountNotice').textContent = message; $('accountNotice').classList.toggle('error', error); };
    const esc = value => String(value ?? '').replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
    const price = value => money(Number(value || 0));
    const date = value => value ? new Date(value).toLocaleString('ru-RU') : 'Дата не указана';
    const empty = text => '<div class="empty-state">' + esc(text) + '</div>';
    let reviews = [];
    let loadedProfile = null;

    function updateAccountNavigation() {
        const role = getRole();
        const cart = $('accountCartLink');
        const managerOrders = $('accountManagerOrdersLink');
        const admin = $('accountAdminLink');
        if (cart) cart.hidden = !['client','admin'].includes(role);
        if (managerOrders) managerOrders.hidden = role !== 'manager';
        if (admin) admin.hidden = role !== 'admin';
    }

    function requireClient() {
        if (!localStorage.getItem('token')) { location.href = 'login.html?mode=login'; return false; }
        if (!['client','manager','admin'].includes(getRole())) { location.href = 'login.html?mode=login'; return false; }
        return true;
    }

    function configureAccountSections() {
        const isManager = getRole() === 'manager';
        const customerSections = ['orders', 'purchases', 'favorites', 'reviews'];
        customerSections.forEach(id => {
            const panel = $(id);
            const link = document.querySelector('.account-menu a[href="#' + id + '"]');
            if (panel) {
                panel.hidden = isManager;
                panel.style.display = isManager ? 'none' : '';
            }
            if (link) {
                link.hidden = isManager;
                link.style.display = isManager ? 'none' : '';
            }
        });
        const stats = $('stats');
        if (stats) {
            stats.hidden = isManager;
            stats.style.display = isManager ? 'none' : '';
        }
    }
    function renderAvatar(url, fullName) {
        const node = $('avatar');
        node.replaceChildren();
        if (url) {
            const image = document.createElement('img');
            const apiBase = (typeof API_HOST !== 'undefined' && API_HOST) ? API_HOST : location.origin;
            image.src = new URL(url, apiBase).href + (url.includes('?') ? '&' : '?') + 'v=' + Date.now();
            image.alt = 'Аватар профиля';
            node.appendChild(image);
        } else {
            node.textContent = (fullName || 'S').trim().charAt(0).toUpperCase();
        }
    }

    let addressMap, addressMarker, addressTileLayer;

    async function ensureLeaflet() {
        if (window.L) return true;
        const sources = [
            'https://cdn.jsdelivr.net/npm/leaflet@1.9.4/dist/leaflet.js',
            'https://unpkg.com/leaflet@1.9.4/dist/leaflet.js'
        ];
        for (const src of sources) {
            const loaded = await new Promise(resolve => {
                let completed = false;
                const finish = value => {
                    if (completed) return;
                    completed = true;
                    clearTimeout(timeout);
                    resolve(value);
                };
                const timeout = setTimeout(() => finish(false), 5000);
                const script = document.createElement('script');
                script.src = src;
                script.async = true;
                script.onload = () => finish(!!window.L);
                script.onerror = () => finish(false);
                document.head.appendChild(script);
            });
            if (loaded) return true;
        }
        return false;
    }

    function showMapStatus(message, error = false) {
        const status = $('addressMapStatus');
        if (!status) return;
        status.textContent = message;
        status.classList.toggle('error', error);
    }

    function initializeAddressMap(profile = {}) {
        const host = $('addressMap');
        if (!host) return;
        if (!window.L) {
            host.textContent = 'Не удалось загрузить библиотеку карты. Вы можете указать адрес вручную.';
            showMapStatus('Карта недоступна. Адрес всё равно можно сохранить вручную.', true);
            return;
        }

        const lat = Number(profile.addressLatitude);
        const lng = Number(profile.addressLongitude);
        const hasPoint = Number.isFinite(lat) && Number.isFinite(lng) &&
            profile.addressLatitude != null && profile.addressLongitude != null;

        if (!addressMap) {
            host.replaceChildren();
            addressMap = L.map(host, { scrollWheelZoom: true })
                .setView(hasPoint ? [lat, lng] : [55.751244, 37.618423], hasPoint ? 15 : 4);

            addressTileLayer = L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
                maxZoom: 19,
                attribution: '&copy; <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener">OpenStreetMap contributors</a>'
            });
            let hasShownTileError = false;
            addressTileLayer.on('tileerror', () => {
                if (!hasShownTileError) {
                    hasShownTileError = true;
                    showMapStatus('Не удалось загрузить часть картографических изображений. Проверьте подключение к интернету.', true);
                }
            });
            addressTileLayer.on('tileload', () => {
                showMapStatus('Карта загружена. Нажмите на нужное место, чтобы сохранить координаты.');
            });
            addressTileLayer.addTo(addressMap);

            addressMap.on('click', event => {
                const pointLat = Number(event.latlng.lat.toFixed(7));
                const pointLng = Number(event.latlng.lng.toFixed(7));
                $('addressLatitude').value = String(pointLat);
                $('addressLongitude').value = String(pointLng);
                if (addressMarker) addressMarker.setLatLng(event.latlng);
                else addressMarker = L.marker(event.latlng).addTo(addressMap);
                showMapStatus('Точка выбрана: ' + pointLat + ', ' + pointLng + '. Введите почтовый адрес в поле выше и сохраните профиль.');
            });
            setTimeout(() => addressMap.invalidateSize(), 150);
        } else if (hasPoint) {
            addressMap.setView([lat, lng], 15);
        }

        if (hasPoint) {
            const point = [lat, lng];
            if (addressMarker) addressMarker.setLatLng(point);
            else addressMarker = L.marker(point).addTo(addressMap);
            showMapStatus('Сохранённая точка адреса: ' + lat + ', ' + lng + '. Нажмите на карту, чтобы изменить её.');
        }
    }

    async function loadWallet() {
        const data = await api('/wallet');
        $('walletBalance').textContent = price(data.balance);
        const host = $('walletTransactions');
        const items = data.transactions || [];
        host.replaceChildren();
        if (!items.length) {
            const emptyMessage = document.createElement('p');
            emptyMessage.className = 'wallet-empty';
            emptyMessage.textContent = 'Операций пока нет. Пополните демо-карту, чтобы начать покупки.';
            host.appendChild(emptyMessage);
            return;
        }
        host.innerHTML = items.map(item => {
            const positive = item.type === 'top_up' || item.type === 'refund';
            const label = item.type === 'top_up' ? 'Пополнение' : item.type === 'refund' ? 'Возврат средств' : 'Покупка';
            const sign = positive ? '+' : '−';
            return '<article class="wallet-transaction"><div><strong>' + esc(label) + '</strong><span>' +
                esc(item.description || item.provider || 'Операция SCP') + '</span><small>' +
                esc(date(item.createdAt)) + '</small></div><b class="' + (positive ? 'positive' : 'negative') + '">' +
                sign + price(item.amount) + '</b></article>';
        }).join('');

        const toggle = $('walletHistoryToggle');
        const collapsed = items.length > 4;
        host.classList.toggle('is-collapsed', collapsed);
        toggle.hidden = !collapsed;
        toggle.setAttribute('aria-expanded', 'false');
        toggle.textContent = 'Показать все операции (' + items.length + ')';
    }

    async function loadProfile() {
        const p = await api('/account/profile');
        loadedProfile = p;
        const cardHolder = $('walletCardHolder');
        const cardNumber = $('walletAccountNumber');
        if (cardHolder) cardHolder.textContent = p.fullName || 'Пользователь SCP';
        if (cardNumber) cardNumber.textContent = p.id ? 'SCP DEMO • ' + String(p.id).padStart(6, '0') : 'SCP DEMO';
        $('fullName').value = p.fullName || '';
        $('email').value = p.email || '';
        const roleLabels = { client: 'Покупатель', manager: 'Менеджер', admin: 'Администратор' };
        const role = String(p.role || getRole()).toLowerCase();
        $('roleBadge').textContent = roleLabels[role] || 'Пользователь';
        renderAvatar(p.avatarUrl, p.fullName);
        $('address').value = p.address || '';
        $('addressLatitude').value = p.addressLatitude ?? '';
        $('addressLongitude').value = p.addressLongitude ?? '';
        initializeAddressMap(p);
        $('ordersCount').textContent = p.ordersCount ?? 0;
        $('favoritesCount').textContent = p.favoritesCount ?? 0;
        $('reviewsCount').textContent = p.reviewsCount ?? 0;
        localStorage.setItem('fullName', p.fullName || '');
    }
    async function loadOrders() {
        const data = await api('/orders?page=1&pageSize=50');
        const items = data.items || [];
        $('ordersCount').textContent = data.total ?? items.length;
        $('ordersList').innerHTML = items.length ? items.map(o => {
            const lines = o.items || [];
            const itemRows = lines.map(i => '<li><span>' + esc(i.name) + ' × ' + Number(i.quantity || 0) +
                '</span><b>' + price(i.sum) + '</b></li>').join('');
            const address = o.deliveryAddress || o.pickupPoint?.address || o.pickupPoint?.name || '—';
            return '<article class="order-card">' +
                '<div class="order-top"><div><h3>Заказ №' + o.id + '</h3><p>' + esc(date(o.createdAt)) + '</p></div>' +
                '<span class="status-pill">' + esc(o.status?.name || 'Без статуса') + '</span></div>' +
                '<p class="order-address"><strong>Доставка:</strong> ' + esc(address) + '</p>' +
                '<div class="order-bottom"><strong>Итого: ' + price(o.total) + '</strong></div>' +
                '<details class="order-lines"><summary>Состав заказа · ' + lines.length + ' позиций</summary>' +
                '<ul class="order-items">' + itemRows + '</ul></details></article>';
        }).join('') : empty('Заказов пока нет.');
    }
    async function loadPurchases() {
        const items = await api('/account/purchases');
        $('purchasesCount').textContent = items.length;
        $('purchasesList').innerHTML = items.length ? items.map(i => '<article class="product-mini">' + (i.imageUrl ? '<img src="' + esc(i.imageUrl) + '" alt="">' : '<img alt="" src="images/placeholder.png">') + '<div><h3>' + esc(i.productName) + '</h3><p>Заказ №' + i.orderId + ' · ' + i.quantity + ' шт.</p><p>' + price(i.sum) + '</p><a href="product.html?id=' + i.productId + '">Открыть товар</a></div></article>').join('') : empty('Выданных покупок пока нет.');
    }
    async function loadFavorites() {
        const items = await api('/account/favorites');
        $('favoritesCount').textContent = items.length;
        $('favoritesList').innerHTML = items.length ? items.map(i => '<article class="product-mini">' + (i.imageUrl ? '<img src="' + esc(i.imageUrl) + '" alt="">' : '<div class="product-placeholder">🧸</div>') + '<div><h3>' + esc(i.name) + '</h3><p>' + price(i.finalPrice ?? i.price) + '</p><a href="product.html?id=' + i.id + '">Открыть товар</a><br><button class="remove-button" data-favorite-remove="' + i.id + '">Убрать из избранного</button></div></article>').join('') : empty('В избранном пока ничего нет.');
    }
    async function loadReviews() {
        reviews = await api('/account/reviews');
        $('reviewsCount').textContent = reviews.length;
        $('reviewsList').innerHTML = reviews.length ? reviews.map(r => '<article class="review-card"><div class="review-top"><div><h3><a class="review-product-link" href="product.html?id=' + encodeURIComponent(r.productId) + '">' + esc(r.productName || ('Товар #' + r.productId)) + '</a></h3><p>' + esc(date(r.createdAt)) + '</p></div><b>' + '★'.repeat(Math.max(0,Math.min(5,r.rating))) + '</b></div><p>' + esc(r.text || 'Без комментария') + '</p><div class="review-actions"><button class="secondary-button" data-review-edit="' + r.id + '">Изменить</button> <button class="remove-button" data-review-delete="' + r.id + '">Удалить</button></div></article>').join('') : empty('Вы ещё не оставляли отзывы.');
    }
    $('address').addEventListener('input', () => {
        $('addressLatitude').value = '';
        $('addressLongitude').value = '';
        if (addressMap && addressMarker) {
            addressMap.removeLayer(addressMarker);
            addressMarker = null;
        }
        showMapStatus('Адрес изменён вручную. Нажмите «Найти адрес на карте» или выберите новую точку, чтобы сохранить актуальные координаты.');
    });

    $('addressMapDetails').addEventListener('toggle', () => {
        if ($('addressMapDetails').open && addressMap) {
            setTimeout(() => addressMap.invalidateSize(), 180);
        }
    });

    let lastAddressSearchAt = 0;
    $('findAddressOnMap').addEventListener('click', async () => {
        const query = $('address').value.trim();
        if (!query) {
            showMapStatus('Сначала введите адрес в поле выше.', true);
            return;
        }
        const now = Date.now();
        if (now - lastAddressSearchAt < 1100) {
            showMapStatus('Подождите секунду перед следующим поиском адреса.', true);
            return;
        }
        lastAddressSearchAt = now;
        showMapStatus('Ищем адрес…');
        try {
            const url = 'https://nominatim.openstreetmap.org/search?format=jsonv2&limit=1&q=' +
                encodeURIComponent(query);
            const response = await fetch(url, { headers: { 'Accept-Language': 'ru' } });
            if (!response.ok) throw new Error('Сервис поиска адресов временно недоступен (' + response.status + ')');
            const matches = await response.json();
            const match = Array.isArray(matches) ? matches[0] : null;
            if (!match) {
                showMapStatus('Адрес не найден. Уточните улицу, дом и город или выберите точку на карте.', true);
                return;
            }
            const lat = Number(Number(match.lat).toFixed(7));
            const lng = Number(Number(match.lon).toFixed(7));
            if (!Number.isFinite(lat) || !Number.isFinite(lng)) {
                showMapStatus('Сервис вернул некорректные координаты. Выберите точку на карте вручную.', true);
                return;
            }
            $('addressLatitude').value = String(lat);
            $('addressLongitude').value = String(lng);
            if (addressMap && window.L) {
                addressMap.setView([lat, lng], 16);
                if (addressMarker) addressMarker.setLatLng([lat, lng]);
                else addressMarker = L.marker([lat, lng]).addTo(addressMap);
            }
            if (match.display_name) $('address').value = match.display_name.slice(0, 300);
            showMapStatus('Адрес найден и отмечен: ' + lat + ', ' + lng + '. Нажмите «Сохранить изменения», чтобы записать его в профиль. Поиск: Nominatim / OpenStreetMap.');
        } catch (error) {
            showMapStatus(error.message + '. Можно выбрать точку вручную или сохранить адрес текстом.', true);
        }
    });

    $('profileForm').addEventListener('submit', async e => { e.preventDefault(); try { const result = await api('/account/profile','PUT',{fullName:$('fullName').value.trim(),address:$('address').value.trim(),addressLatitude:$('addressLatitude').value===''?null:Number($('addressLatitude').value),addressLongitude:$('addressLongitude').value===''?null:Number($('addressLongitude').value)}); localStorage.setItem('fullName',result.fullName); renderAvatar(result.avatarUrl, result.fullName); $('walletCardHolder').textContent = result.fullName || 'Пользователь SCP'; notice('Данные профиля сохранены.'); } catch(err) { notice(err.message,true); } });
    $('avatarForm').addEventListener('submit', async e => {
        e.preventDefault();
        const file = $('avatarFile').files[0];
        if (!file) { notice('Выберите изображение.', true); return; }
        if (file.size > 3 * 1024 * 1024) { notice('Размер изображения не должен превышать 3 МБ.', true); return; }
        const form = new FormData();
        form.append('file', file);
        try {
            const host = (typeof API_HOST !== 'undefined') ? API_HOST : '';
            const response = await fetch(host + '/api/account/avatar', {
                method: 'POST',
                headers: { Authorization: 'Bearer ' + localStorage.getItem('token'), 'ngrok-skip-browser-warning': '1' },
                body: form
            });
            const result = await response.json().catch(() => null);
            if (!response.ok) throw new Error(result?.error || 'Не удалось загрузить аватар');
            renderAvatar(result.avatarUrl, $('fullName').value);
            $('avatarFile').value = '';
            notice('Аватар сохранён.');
        } catch (error) { notice(error.message, true); }
    });
    $('passwordForm').addEventListener('submit', async e => { e.preventDefault(); const next=$('newPassword').value; if(next!==$('repeatPassword').value){notice('Новые пароли не совпадают.',true);return;} try { await api('/account/change-password','POST',{currentPassword:$('currentPassword').value,newPassword:next}); e.target.reset(); notice('Пароль успешно изменён.'); } catch(err){notice(err.message,true);} });
    document.addEventListener('click', async e => {
        const fav=e.target.closest('[data-favorite-remove]'); const edit=e.target.closest('[data-review-edit]'); const del=e.target.closest('[data-review-delete]');
        try {
            if(fav){await api('/account/favorites/'+fav.dataset.favoriteRemove,'DELETE');notice('Товар удалён из избранного.');await loadFavorites();}
            if(edit){const r=reviews.find(x=>String(x.id)===edit.dataset.reviewEdit);if(!r)return;const rating=prompt('Новая оценка от 1 до 5:',r.rating);if(rating===null)return;const text=prompt('Текст отзыва:',r.text||'');if(text===null)return;await api('/account/reviews/'+r.id,'PUT',{rating:Number(rating),text});notice('Отзыв обновлён.');await loadReviews();}
            if(del && confirm('Удалить этот отзыв?')){await api('/account/reviews/'+del.dataset.reviewDelete,'DELETE');notice('Отзыв удалён.');await loadReviews();}
        } catch(err){notice(err.message,true);}
    });
    $('walletHistoryToggle').addEventListener('click', () => {
        const host = $('walletTransactions');
        const toggle = $('walletHistoryToggle');
        const expanded = toggle.getAttribute('aria-expanded') === 'true';
        host.classList.toggle('is-collapsed', expanded);
        toggle.setAttribute('aria-expanded', String(!expanded));
        toggle.textContent = expanded
            ? 'Показать все операции (' + host.querySelectorAll('.wallet-transaction').length + ')'
            : 'Свернуть историю';
    });

    $('walletTopUpButton').addEventListener('click', () => {
        $('walletTopUpNotice').textContent = '';
        $('walletTopUpDialog').showModal();
    });
    $('walletTopUpClose').addEventListener('click', () => $('walletTopUpDialog').close());
    document.querySelectorAll('[data-wallet-amount]').forEach(button => {
        button.addEventListener('click', () => { $('walletTopUpAmount').value = button.dataset.walletAmount; });
    });
    $('walletTopUpForm').addEventListener('submit', async event => {
        event.preventDefault();
        const amount = Number($('walletTopUpAmount').value);
        const provider = $('walletTopUpProvider').value;
        const submit = $('walletTopUpSubmit');
        $('walletTopUpNotice').textContent = '';
        if (!Number.isFinite(amount) || amount < 100 || amount > 100000) {
            $('walletTopUpNotice').textContent = 'Сумма должна быть от 100 до 100 000 ₽.';
            return;
        }
        submit.disabled = true;
        submit.textContent = 'Пополняем…';
        try {
            const result = await api('/wallet/top-up', 'POST', { amount, provider });
            await loadWallet();
            $('walletTopUpDialog').close();
            notice(result.message || 'Демо-баланс пополнен.');
        } catch (error) {
            $('walletTopUpNotice').textContent = error.message || 'Не удалось пополнить демо-карту.';
        } finally {
            submit.disabled = false;
            submit.textContent = 'Пополнить демо-карту';
        }
    });
    $('logoutLink').addEventListener('click',e=>{e.preventDefault();logout();});
    async function init() {
        if (!requireClient()) return;
        updateAccountNavigation();
        configureAccountSections();

        const mapPromise = ensureLeaflet();
        const isManager = getRole() === 'manager';

        // Менеджер управляет только собственным профилем и безопасностью.
        // Заказы всех клиентов остаются в manager-orders.html и не подмешиваются в личный кабинет.
        const sections = isManager
            ? [['профиль', loadProfile]]
            : [
                ['профиль', loadProfile],
                ['заказы', loadOrders],
                ['покупки', loadPurchases],
                ['избранное', loadFavorites],
                ['отзывы', loadReviews]
            ];
        const failures = [];
        await Promise.all(sections.map(async ([name, load]) => {
            try { await load(); }
            catch (error) {
                failures.push(name + ': ' + error.message);
                if (/401|авторизац/i.test(error.message)) {
                    setTimeout(() => location.href = 'login.html?mode=login', 900);
                }
            }
        }));

        const mapAvailable = await mapPromise;
        initializeAddressMap(loadedProfile || {});
        if (!mapAvailable) showMapStatus('Карта не загрузилась с двух источников. Введите адрес вручную; для выбора координат проверьте доступ к CDN и картографическим серверам.', true);

        const walletSection = $('walletSection');
        const hasWallet = ['client', 'admin'].includes(getRole());
        if (walletSection) walletSection.hidden = !hasWallet;
        if (hasWallet) {
            try { await loadWallet(); }
            catch (error) { notice('Не удалось загрузить SCP-карту: ' + error.message, true); }
        }

        if (failures.length) notice('Не удалось загрузить: ' + failures.join(' · '), true);
    }
    init();
})();