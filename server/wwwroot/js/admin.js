(() => {
    const $ = id => document.getElementById(id);
    const esc = value => String(value ?? '').replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
    const price = value => money(Number(value || 0));
    const asset = value => value && value.startsWith('/') && typeof API_HOST !== 'undefined' && API_HOST ? API_HOST + value : value;
    const date = value => value ? new Date(value).toLocaleString('ru-RU') : '—';
    const notice = (message, error = false) => {
        $('adminNotice').textContent = message;
        $('adminNotice').classList.toggle('error', error);
    };

    let categories = [], brands = [], ageGroups = [], warehouses = [], pickupPoints = [], roles = [], users = [], orders = [], statuses = [];
    let productPage = 1;
    let productImages = [];
    function renderProductImagePreviews() {
        const box = $('productImagePreviews'); if (!box) return; box.replaceChildren();
        productImages.forEach((url, index) => {
            const item=document.createElement('div'); item.className='product-image-preview-item';
            const image=document.createElement('img'); image.src=asset(url); image.alt='Фотография товара '+(index+1);
            const remove=document.createElement('button'); remove.type='button'; remove.className='admin-small danger'; remove.textContent='Удалить';
            remove.addEventListener('click',()=>{productImages.splice(index,1);renderProductImagePreviews();});
            item.append(image,remove); box.appendChild(item);
        });
    }

    function requireAdmin() {
        if (!localStorage.getItem('token')) {
            location.href = 'login.html?mode=login';
            return false;
        }
        if (getRole() !== 'admin') {
            notice('Доступ разрешён только администратору.', true);
            document.querySelectorAll('.admin-section,.admin-tabs').forEach(node => node.hidden = true);
            return false;
        }
        return true;
    }

    function showTab(name) {
        document.querySelectorAll('[data-admin-tab]').forEach(button => button.classList.toggle('active', button.dataset.adminTab === name));
        document.querySelectorAll('.admin-section').forEach(section => section.classList.toggle('active', section.id === 'section-' + name));
    }
    document.querySelectorAll('[data-admin-tab]').forEach(button => button.addEventListener('click', () => showTab(button.dataset.adminTab)));

    function fillSelect(select, items, placeholder, selected = '') {
        select.replaceChildren();
        if (placeholder !== null) select.appendChild(new Option(placeholder, ''));
        items.forEach(item => {
            const option = new Option(item.name, item.id);
            select.appendChild(option);
        });
        if (selected !== '') select.value = String(selected);
    }

    async function loadDictionaries() {
        const [c, b, a, w, p, r, st, u] = await Promise.all([
            api('/categories'), api('/brands'), api('/age-groups'),
            api('/admin/warehouses'), api('/pickup-points'), api('/admin/roles'),
            api('/orders/statuses'), api('/admin/users?page=1&pageSize=100')
        ]);
        categories = c; brands = b; ageGroups = a; warehouses = w;
        pickupPoints = p; roles = r; statuses = st; users = u.items || [];
        fillSelect($('productCategory'), categories, 'Выберите категорию');
        fillSelect($('productCategoryFilter'), categories, 'Все категории');
        fillSelect($('productBrandFilter'), brands, 'Все бренды');
        fillSelect($('productBrand'), brands, 'Выберите бренд');
        fillSelect($('productAgeGroup'), ageGroups, 'Не указана');
        fillSelect($('orderPickupPoint'), pickupPoints, 'Домашний адрес пользователя');
        fillSelect($('newUserRole'), roles, null);
        fillSelect($('userRoleFilter'), roles, 'Все роли');
        fillSelect($('orderStatusFilter'), statuses, 'Все статусы');
        fillSelect($('orderCustomer'), users.map(user => ({id:user.id,name:user.fullName + ' · ' + user.email})), 'Выберите пользователя');
    }

    async function uploadFile(url, file) {
        const form = new FormData();
        form.append('file', file);
        const response = await fetch((typeof API_HOST !== 'undefined' ? API_HOST : '') + '/api' + url, {
            method: 'POST',
            headers: {
                Authorization: 'Bearer ' + localStorage.getItem('token'),
                'ngrok-skip-browser-warning': '1'
            },
            body: form
        });
        const result = await response.json().catch(() => null);
        if (!response.ok) throw new Error(result?.error || 'Ошибка загрузки файла: ' + response.status);
        return result;
    }

    // -------------------- Товары --------------------
    async function loadProducts() {
        const params = new URLSearchParams({page:String(productPage), pageSize:'100', sort:$('productSort').value});
        const query = $('productSearch').value.trim();
        if (query) params.set('search', query);
        if ($('productCategoryFilter').value) params.set('categoryId', $('productCategoryFilter').value);
        if ($('productBrandFilter').value) params.set('brandId', $('productBrandFilter').value);
        try {
            const result = await api('/admin/products?' + params);
            $('productsCount').textContent = result.total;
            const rows = result.items || [];
            $('productsTable').innerHTML = rows.length ? rows.map(p => `
                <tr>
                    <td><div class="admin-product-cell">${p.imageUrl ? '<img src="'+esc(asset(p.imageUrl))+'" alt="">' : '<span class="admin-thumb-placeholder">🧸</span>'}<b>${esc(p.name)}</b></div></td>
                    <td>${esc(p.sku)}</td><td>${esc(p.category)}</td>
                    <td>${price(p.finalPrice ?? p.retailPrice)}</td>
                    <td>${Number(p.totalQuantity||0)} <small>(резерв ${Number(p.reserved||0)})</small></td>
                    <td class="action-cell"><button class="admin-small" data-edit-product="${p.id}">Изменить</button><button class="admin-small danger" data-delete-product="${p.id}">Удалить</button></td>
                </tr>`).join('') : '<tr><td colspan="6" class="table-empty">Товары не найдены.</td></tr>';
        } catch (error) {
            $('productsTable').innerHTML = '<tr><td colspan="6" class="table-empty">'+esc(error.message)+'</td></tr>';
            notice(error.message, true);
        }
    }

    function resetProductForm() {
        $('productForm').reset();
        $('productId').value = '';
        $('productImageUrl').value = '';
        $('productImageFile').value = '';
        productImages = []; renderProductImagePreviews();
        $('productImagePreview').hidden = true;
        $('productImagePreview').removeAttribute('src');
        $('stockRows').replaceChildren();
        $('productEditorTitle').textContent = 'Новый товар';
    }
    function openProductEditor() {
        $('productEditor').hidden = false;
        $('productEditor').scrollIntoView({behavior:'smooth',block:'start'});
    }
    function addStockRow(stock = {}) {
        const row = document.createElement('div');
        row.className = 'stock-row';
        const select = document.createElement('select');
        select.setAttribute('aria-label','Склад');
        fillSelect(select, warehouses, 'Выберите склад', stock.warehouseId ?? '');
        const quantity = document.createElement('input');
        quantity.type = 'number'; quantity.min = '0'; quantity.value = String(stock.quantity ?? 0); quantity.placeholder = 'Количество';
        quantity.setAttribute('aria-label','Количество');
        const reserved = document.createElement('input');
        reserved.type = 'number'; reserved.min = '0'; reserved.value = String(stock.reserved ?? 0); reserved.placeholder = 'Резерв';
        reserved.setAttribute('aria-label','Резерв');
        const remove = document.createElement('button');
        remove.type = 'button'; remove.className = 'admin-small danger'; remove.textContent = 'Убрать';
        remove.addEventListener('click', () => row.remove());
        row.append(select, quantity, reserved, remove);
        $('stockRows').appendChild(row);
    }
    async function editProduct(id) {
        try {
            const p = await api('/admin/products/' + id);
            resetProductForm();
            $('productEditorTitle').textContent = 'Редактировать товар №' + id;
            $('productId').value = p.id;
            $('productSku').value = p.sku || '';
            $('productName').value = p.name || '';
            $('productDescription').value = p.description || '';
            $('productCategory').value = String(p.categoryId);
            $('productBrand').value = String(p.brandId);
            $('productAgeGroup').value = p.ageGroupId == null ? '' : String(p.ageGroupId);
            $('productRetailPrice').value = p.retailPrice;
            $('productPurchasePrice').value = p.purchasePrice;
            $('productDiscount').value = p.discountPercent;
            productImages = Array.isArray(p.images) && p.images.length ? [...p.images] : (p.imageUrl ? [p.imageUrl] : []);
            $('productImageUrl').value = productImages[0] || ''; renderProductImagePreviews();
            if (productImages[0]) { $('productImagePreview').src = asset(productImages[0]); $('productImagePreview').hidden = false; }
            $('productAttributes').value = (p.attributes || []).map(x => x.name + ': ' + x.value).join('\n');
            (p.stock || []).forEach(addStockRow);
            openProductEditor();
        } catch (error) { notice(error.message, true); }
    }

    $('newProductBtn').addEventListener('click', () => {
        resetProductForm();
        openProductEditor();
    });
    ['closeProductEditor','cancelProductEditor'].forEach(id => $(id).addEventListener('click', () => $('productEditor').hidden = true));
    $('addStockRow').addEventListener('click', () => addStockRow());

    $('uploadProductImage').addEventListener('click', async () => {
        const files = [...$('productImageFile').files];
        if (!files.length) { notice('Выберите одну или несколько фотографий товара.', true); return; }
        if (productImages.length + files.length > 12) { notice('Можно добавить не более 12 фотографий.', true); return; }
        try {
            for (const file of files) { const result = await uploadFile('/admin/products/image', file); productImages.push(result.imageUrl); }
            $('productImageUrl').value = productImages[0] || '';
            $('productImagePreview').src = productImages[0] ? asset(productImages[0]) : '';
            $('productImagePreview').hidden = !productImages.length;
            renderProductImagePreviews(); $('productImageFile').value = '';
            notice('Фотографии загружены. Сохраните карточку товара.');
        } catch (error) { notice(error.message, true); }
    });

    $('productForm').addEventListener('submit', async event => {
        event.preventDefault();
        const id = $('productId').value;
        const attributes = $('productAttributes').value.split(/\r?\n/).map(line => {
            const index = line.indexOf(':');
            return index < 0 ? null : {name:line.slice(0,index).trim(), value:line.slice(index+1).trim()};
        }).filter(x => x && x.name && x.value);
        const stock = [...$('stockRows').children].map(row => ({
            warehouseId:Number(row.children[0].value),
            quantity:Number(row.children[1].value),
            reserved:Number(row.children[2].value)
        }));
        if (stock.some(x => !x.warehouseId)) { notice('Выберите склад для каждой строки остатков.', true); return; }
        const body = {
            sku:$('productSku').value.trim(), name:$('productName').value.trim(),
            description:$('productDescription').value.trim() || null,
            categoryId:Number($('productCategory').value), brandId:Number($('productBrand').value),
            ageGroupId:$('productAgeGroup').value ? Number($('productAgeGroup').value) : null,
            retailPrice:Number($('productRetailPrice').value), purchasePrice:Number($('productPurchasePrice').value),
            discountPercent:Number($('productDiscount').value), imageUrl:productImages[0] || null,
            images:productImages, attributes, stock
        };
        try {
            if (id) await api('/admin/products/' + id, 'PUT', body);
            else await api('/admin/products', 'POST', body);
            $('productEditor').hidden = true;
            notice(id ? 'Карточка товара обновлена.' : 'Товар добавлен.');
            await loadProducts();
        } catch (error) { notice(error.message, true); }
    });

    $('productFilters').addEventListener('submit', event => { event.preventDefault(); productPage = 1; loadProducts(); });
    ['productCategoryFilter','productBrandFilter','productSort'].forEach(id => $(id).addEventListener('change', () => { productPage = 1; loadProducts(); }));
    $('productsTable').addEventListener('click', async event => {
        const edit = event.target.closest('[data-edit-product]');
        const del = event.target.closest('[data-delete-product]');
        if (edit) await editProduct(edit.dataset.editProduct);
        if (del && confirm('Удалить товар из каталога? Если он уже входит в заказ, сервер запретит удаление.')) {
            try { await api('/admin/products/' + del.dataset.deleteProduct, 'DELETE'); notice('Товар удалён.'); await loadProducts(); }
            catch (error) { notice(error.message, true); }
        }
    });

    // -------------------- Заказы --------------------
    async function loadOrders() {
        const params = new URLSearchParams({page:'1',pageSize:'100'});
        if ($('orderStatusFilter').value) params.set('status',$('orderStatusFilter').value);
        if ($('orderUserFilter').value.trim()) params.set('userId',$('orderUserFilter').value.trim());
        try {
            const result = await api('/orders?' + params);
            orders = result.items || [];
            $('ordersCount').textContent = result.total ?? orders.length;
            renderOrders();
        } catch (error) { $('ordersTable').innerHTML = '<tr><td colspan="7" class="table-empty">'+esc(error.message)+'</td></tr>'; notice(error.message,true); }
    }
    function renderOrders() {
        $('ordersTable').innerHTML = orders.length ? orders.map(o => {
            const address = o.deliveryAddress || o.pickupPoint?.address || 'Адрес не указан';
            const deliveryType = o.deliveryAddress ? 'Доставка домой' : (o.pickupPoint?.name || 'Пункт выдачи');
            const lines = (o.items || []).map(i => esc(i.name) + ' × ' + i.quantity).join('<br>');
            const statusOptions = statuses.map(s => '<option value="'+s.id+'" '+(s.id===o.status?.id?'selected':'')+'>'+esc(s.name)+'</option>').join('');
            return `<tr>
                <td><b>№${o.id}</b><small>${esc(date(o.createdAt))}</small></td>
                <td>${esc(o.customer?.fullName)}<small>#${o.customer?.id} · ${esc(o.customer?.email)}</small></td>
                <td>${esc(deliveryType)}<small>${esc(address)}</small></td>
                <td>${lines || '—'}<small>${o.totalQuantity||0} шт.</small></td>
                <td><b>${price(o.total)}</b></td>
                <td><select class="table-select" data-order-status="${o.id}">${statusOptions}</select></td>
                <td class="action-cell"><button class="admin-small" data-save-order="${o.id}">Статус</button><button class="admin-small" data-edit-order-address="${o.id}">Адрес</button><button class="admin-small" data-set-order-pickup="${o.id}">Пункт</button><button class="admin-small" data-edit-order-items="${o.id}">Состав</button><button class="admin-small danger" data-delete-order="${o.id}">Удалить</button></td>
            </tr>`;
        }).join('') : '<tr><td colspan="7" class="table-empty">Заказы не найдены.</td></tr>';
    }
    $('orderFilters').addEventListener('submit', event => { event.preventDefault(); loadOrders(); });
    $('refreshOrders').addEventListener('click', loadOrders);
    $('ordersTable').addEventListener('click', async event => {
        const save = event.target.closest('[data-save-order]');
        const editAddress = event.target.closest('[data-edit-order-address]');
        const del = event.target.closest('[data-delete-order]');
        const editItems = event.target.closest('[data-edit-order-items]');
        const setPickup = event.target.closest('[data-set-order-pickup]');
        try {
            if (save) {
                const id = Number(save.dataset.saveOrder);
                const statusId = Number(document.querySelector('[data-order-status="'+id+'"]').value);
                await api('/orders/' + id + '/status', 'PUT', {statusId});
                notice('Статус заказа №' + id + ' обновлён.');
                await loadOrders();
            }
            if (editAddress) {
                const id = Number(editAddress.dataset.editOrderAddress);
                const order = orders.find(x => x.id === id);
                const current = order?.deliveryAddress || order?.pickupPoint?.address || '';
                const address = prompt('Новый адрес доставки (пустой адрес не допускается):', current);
                if (address === null) return;
                const nextAddress = address.trim();
                const sameAddress = nextAddress === current;
                await api('/admin/orders/' + id, 'PUT', {
                    deliveryAddress: nextAddress,
                    deliveryLatitude: sameAddress ? (order?.deliveryLatitude ?? null) : null,
                    deliveryLongitude: sameAddress ? (order?.deliveryLongitude ?? null) : null
                });
                notice('Адрес заказа №' + id + ' обновлён.');
                await loadOrders();
            }
            if (setPickup) {
                const id = Number(setPickup.dataset.setOrderPickup);
                const order = orders.find(x => x.id === id);
                if (!order) return;
                const availablePoints = pickupPoints.map(point => point.id + ': ' + point.name + ' — ' + point.address).join('\n');
                const selected = prompt('Введите ID пункта выдачи (домашний адрес можно выбрать кнопкой «Адрес»):\n' + availablePoints, order.pickupPoint?.id ?? '');
                if (selected === null) return;
                const pickupPointId = Number(selected.trim());
                if (!Number.isInteger(pickupPointId) || !pickupPoints.some(point => point.id === pickupPointId)) {
                    notice('Укажите ID существующего пункта выдачи.', true);
                    return;
                }
                await api('/admin/orders/' + id, 'PUT', {pickupPointId});
                notice('Способ доставки заказа №' + id + ' изменён.');
                await loadOrders();
            }
            if (editItems) {
                const id = Number(editItems.dataset.editOrderItems);
                const order = orders.find(x => x.id === id);
                if (!order) return;
                const currentLines = (order.items || []).map(item => item.productId + ':' + item.quantity).join(', ');
                const value = prompt('Новый состав в формате ID:количество, например 12:2,13:1', currentLines);
                if (value === null) return;
                const items = value.split(',').map(part => {
                    const [productId, quantity] = part.trim().split(':').map(Number);
                    return {productId, quantity};
                }).filter(item => item.productId > 0 && item.quantity > 0);
                if (!items.length) { notice('Укажите хотя бы одну позицию в формате ID:количество.', true); return; }
                await api('/admin/orders/' + id, 'PUT', {items});
                notice('Состав заказа №' + id + ' обновлён; резервы на складах пересчитаны.');
                await loadOrders();
            }
            if (del && confirm('Удалить заказ №' + del.dataset.deleteOrder + '? Резерв товара будет возвращён на склад.')) {
                await api('/admin/orders/' + del.dataset.deleteOrder, 'DELETE');
                notice('Заказ удалён.');
                await loadOrders();
            }
        } catch (error) { notice(error.message,true); }
    });

    $('newOrderBtn')?.addEventListener('click', () => {
        $('orderEditor').hidden = false;
        $('orderEditor').scrollIntoView({behavior:'smooth',block:'start'});
    });
    function openOrderEditor(){ $('orderEditor').hidden = false; $('orderEditor').scrollIntoView({behavior:'smooth',block:'start'}); }
    ['closeOrderEditor','cancelOrderEditor'].forEach(id => $(id).addEventListener('click', () => $('orderEditor').hidden = true));
    $('orderCreateForm').addEventListener('submit', async event => {
        event.preventDefault();
        const lines = $('orderLines').value.split(',').map(part => {
            const [productId,quantity] = part.trim().split(':').map(Number);
            return {productId,quantity};
        }).filter(x => x.productId > 0 && x.quantity > 0);
        if (!lines.length) { notice('Укажите товары в формате ID:количество.',true); return; }
        try {
            const body = {
                userId:Number($('orderCustomer').value),
                pickupPointId:$('orderPickupPoint').value ? Number($('orderPickupPoint').value) : null,
                items:lines
            };
            const created = await api('/admin/orders','POST',body);
            $('orderCreateForm').reset();
            $('orderEditor').hidden = true;
            notice('Заказ №' + created.id + ' создан.');
            await loadOrders();
        } catch (error) { notice(error.message,true); }
    });

    // -------------------- Пункты выдачи --------------------
    async function loadPickupPoints() {
        try {
            pickupPoints = await api('/pickup-points');
            $('pickupTable').innerHTML = pickupPoints.length ? pickupPoints.map(p => `<tr>
                <td><b>${esc(p.name)}</b></td><td>${esc(p.address)}</td><td>${esc(p.phone||'—')}</td>
                <td class="action-cell"><button class="admin-small" data-edit-pickup="${p.id}">Изменить</button><button class="admin-small danger" data-delete-pickup="${p.id}">Удалить</button></td>
            </tr>`).join('') : '<tr><td colspan="4" class="table-empty">Пункты выдачи пока не добавлены.</td></tr>';
            fillSelect($('orderPickupPoint'), pickupPoints, 'Домашний адрес пользователя');
        } catch (error) { $('pickupTable').innerHTML = '<tr><td colspan="4">'+esc(error.message)+'</td></tr>'; }
    }
    function resetPickup(){ $('pickupForm').reset(); $('pickupId').value=''; $('pickupEditorTitle').textContent='Новый пункт'; }
    function openPickup(){ $('pickupEditor').hidden=false; $('pickupEditor').scrollIntoView({behavior:'smooth',block:'start'}); }
    $('newPickupBtn').addEventListener('click',()=>{resetPickup();openPickup();});
    ['closePickupEditor','cancelPickupEditor'].forEach(id=>$(id).addEventListener('click',()=>$('pickupEditor').hidden=true));
    $('pickupTable').addEventListener('click',async event=>{
        const edit=event.target.closest('[data-edit-pickup]'),del=event.target.closest('[data-delete-pickup]');
        if(edit){
            const p=pickupPoints.find(x=>x.id===Number(edit.dataset.editPickup));if(!p)return;
            $('pickupId').value=p.id;$('pickupName').value=p.name;$('pickupAddress').value=p.address;$('pickupPhone').value=p.phone||'';
            $('pickupEditorTitle').textContent='Редактировать пункт №'+p.id;openPickup();
        }
        if(del&&confirm('Удалить этот пункт выдачи? Используемый в заказах пункт удалить нельзя.')){
            try{await api('/pickup-points/'+del.dataset.deletePickup,'DELETE');notice('Пункт выдачи удалён.');await loadPickupPoints();}
            catch(error){notice(error.message,true);}
        }
    });
    $('pickupForm').addEventListener('submit',async event=>{
        event.preventDefault();
        const id=$('pickupId').value;
        const body={name:$('pickupName').value.trim(),address:$('pickupAddress').value.trim(),phone:$('pickupPhone').value.trim()||null};
        try{
            if(id)await api('/pickup-points/'+id,'PUT',body);else await api('/pickup-points','POST',body);
            $('pickupEditor').hidden=true;notice(id?'Пункт выдачи обновлён.':'Пункт выдачи добавлен.');await loadPickupPoints();
        }catch(error){notice(error.message,true);}
    });

    // -------------------- Пользователи --------------------
    async function loadUsers(){
        const params=new URLSearchParams({page:'1',pageSize:'100'});
        if($('userSearch').value.trim())params.set('search',$('userSearch').value.trim());
        if($('userRoleFilter').value)params.set('roleId',$('userRoleFilter').value);
        try{
            const result=await api('/admin/users?'+params);
            users=result.items||[];$('usersCount').textContent=result.total??users.length;
            $('usersTable').innerHTML=users.length?users.map(u=>{
                const roleOptions=roles.map(r=>'<option value="'+r.id+'" '+(r.id===u.roleId?'selected':'')+'>'+esc(r.name)+'</option>').join('');
                return `<tr>
                    <td><div class="admin-user-cell">${u.avatarUrl?'<img src="'+esc(asset(u.avatarUrl))+'" alt="">':'<span class="admin-user-placeholder">♙</span>'}<div><b>${esc(u.fullName)}</b><small>#${u.id} · ${esc(date(u.createdAt))}</small></div></div></td>
                    <td>${esc(u.email)}</td><td>${esc(u.address||'—')}</td>
                    <td><select class="table-select" data-user-role="${u.id}">${roleOptions}</select></td>
                    <td>${u.ordersCount||0}</td>
                    <td class="action-cell"><button class="admin-small" data-save-user-role="${u.id}">Роль</button><button class="admin-small" data-edit-user="${u.id}">Изменить</button><button class="admin-small danger" data-delete-user="${u.id}">Удалить</button></td>
                </tr>`;
            }).join(''):'<tr><td colspan="6" class="table-empty">Пользователи не найдены.</td></tr>';
        }catch(error){$('usersTable').innerHTML='<tr><td colspan="6">'+esc(error.message)+'</td></tr>';notice(error.message,true);}
    }
    $('userFilters').addEventListener('submit',event=>{event.preventDefault();loadUsers();});
    function openUserEditor(){ $('userEditor').hidden=false; $('userEditor').scrollIntoView({behavior:'smooth',block:'start'}); }
    $('newUserBtn').addEventListener('click',()=>{ $('userCreateForm').reset();openUserEditor();});
    ['closeUserEditor','cancelUserEditor'].forEach(id=>$(id).addEventListener('click',()=>$('userEditor').hidden=true));
    $('userCreateForm').addEventListener('submit',async event=>{
        event.preventDefault();
        const body={fullName:$('newUserName').value.trim(),email:$('newUserEmail').value.trim(),password:$('newUserPassword').value,roleId:Number($('newUserRole').value)};
        try{await api('/admin/users','POST',body);$('userEditor').hidden=true;notice('Пользователь создан.');await loadUsers();}
        catch(error){notice(error.message,true);}
    });
    $('usersTable').addEventListener('click',async event=>{
        const saveRole=event.target.closest('[data-save-user-role]'),edit=event.target.closest('[data-edit-user]'),del=event.target.closest('[data-delete-user]');
        try{
            if(saveRole){
                const id=Number(saveRole.dataset.saveUserRole),roleId=Number(document.querySelector('[data-user-role="'+id+'"]').value);
                await api('/admin/users/'+id+'/role','PUT',{roleId});notice('Роль пользователя обновлена.');await loadUsers();
            }
            if(edit){
                const id=Number(edit.dataset.editUser),user=users.find(x=>x.id===id);if(!user)return;
                const fullName=prompt('Имя пользователя:',user.fullName);if(fullName===null)return;
                const email=prompt('Email:',user.email);if(email===null)return;
                const address=prompt('Адрес:',user.address||'');if(address===null)return;
                const roleId=Number(document.querySelector('[data-user-role="'+id+'"]').value);
                await api('/admin/users/'+id,'PUT',{fullName:fullName.trim(),email:email.trim(),address:address.trim()||null,roleId});
                notice('Данные пользователя обновлены.');await loadUsers();
            }
            if(del&&confirm('Удалить пользователя? Его корзина, отзывы и заказы будут удалены; резервы незавершённых заказов вернутся на склад.')){
                await api('/admin/users/'+del.dataset.deleteUser,'DELETE');notice('Пользователь удалён.');await loadUsers();await loadOrders();
            }
        }catch(error){notice(error.message,true);}
    });

    $('logoutLink').addEventListener('click',event=>{event.preventDefault();logout();});

    async function init(){
        if(!requireAdmin())return;
        try{
            await loadDictionaries();
            await Promise.all([loadProducts(),loadOrders(),loadPickupPoints(),loadUsers()]);
        }catch(error){notice(error.message,true);}
    }
    init();
})();
