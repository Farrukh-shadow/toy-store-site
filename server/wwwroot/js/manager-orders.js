(() => {
    const $ = id => document.getElementById(id);
    const esc = value => String(value ?? '').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
    const price = value => money(Number(value || 0));
    const date = value => value ? new Date(value).toLocaleString('ru-RU') : 'Дата не указана';
    let page=1,total=0,pageSize=20,orders=[];
    const notice=(message,error=false)=>{$('managerNotice').textContent=message;$('managerNotice').style.color=error?'#c33':'#39845a';};
    function guard(){if(!localStorage.getItem('token')){location.href='login.html?mode=login';return false;}if(!['manager','admin'].includes(getRole())){notice('Доступ разрешён только менеджеру или администратору.',true);$('ordersList').innerHTML='<div class="empty-state">У вашей учётной записи нет доступа к списку всех заказов.</div>';return false;}return true;}
    async function loadStatuses(){const statuses=await api('/orders/statuses');$('statusFilter').innerHTML='<option value="">Все статусы</option>'+statuses.map(s=>'<option value="'+esc(s.name)+'">'+esc(s.name)+'</option>').join('');}
    function renderOrders(){
        $('totalOrders').textContent=total;$('shownOrders').textContent=orders.length;$('pageNumber').textContent=page;
        $('paginationInfo').textContent='Страница '+page+' · '+total+' заказов';$('prevPage').disabled=page<=1;$('nextPage').disabled=page*pageSize>=total;
        $('ordersList').innerHTML=orders.length?orders.map(o=>'<article class="order-row"><div class="order-row-main"><div class="order-meta"><span class="order-id">Заказ №'+o.id+'</span><small>'+esc(date(o.createdAt))+'</small><span class="status-pill">'+esc(o.status?.name||'Без статуса')+'</span></div><div class="order-customer"><b>'+esc(o.customer?.fullName||'Клиент')+'</b><br>'+esc(o.customer?.email||'')+'<br><small>ID клиента: '+esc(o.customer?.id??'—')+'</small></div><div class="order-meta"><b>'+(o.deliveryAddress?'Доставка домой':esc(o.pickupPoint?.name||'Пункт не указан'))+'</b><small>'+esc(o.deliveryAddress||o.pickupPoint?.address||'')+'</small><small>'+((o.items||[]).length)+' позиций · '+(o.totalQuantity||0)+' шт.</small></div><div class="order-total">'+price(o.total)+'<br><button class="details-button" type="button" data-order-details="'+o.id+'">Подробнее</button></div></div><div class="order-details" id="details-'+o.id+'" hidden><b>Состав заказа</b><ul>'+((o.items||[]).map(i=>'<li>'+esc(i.name)+' ('+esc(i.sku)+') — '+i.quantity+' × '+price(i.price)+' = '+price(i.sum)+'</li>').join('')||'<li>Нет позиций</li>')+'</ul><b>Пункт выдачи:</b> '+esc(o.deliveryAddress||o.pickupPoint?.address||'—')+'<br><b>Телефон:</b> '+esc(o.pickupPoint?.phone||'не указан')+'<br><b>Итого:</b> '+price(o.total)+'</div></article>').join(''):'<div class="empty-state">По заданным фильтрам заказы не найдены.</div>';
    }
    async function loadOrders(){pageSize=Number($('pageSize').value);const params=new URLSearchParams({page:String(page),pageSize:String(pageSize)});const status=$('statusFilter').value;const user=$('userFilter').value.trim();if(status)params.set('status',status);if(user)params.set('userId',user);try{const result=await api('/orders?'+params.toString());orders=result.items||[];total=result.total||0;renderOrders();notice('Список заказов обновлён.');}catch(err){notice(err.message,true);$('ordersList').innerHTML='<div class="empty-state">'+esc(err.message)+'</div>';}}
    $('filtersForm').addEventListener('submit',e=>{e.preventDefault();page=1;loadOrders();});
    $('refreshBtn').addEventListener('click',loadOrders);
    $('clearFilters').addEventListener('click',()=>{$('statusFilter').value='';$('userFilter').value='';$('pageSize').value='20';page=1;loadOrders();});
    $('prevPage').addEventListener('click',()=>{if(page>1){page--;loadOrders();}});
    $('nextPage').addEventListener('click',()=>{if(page*pageSize<total){page++;loadOrders();}});
    $('ordersList').addEventListener('click',e=>{const btn=e.target.closest('[data-order-details]');if(!btn)return;const panel=$('details-'+btn.dataset.orderDetails);panel.hidden=!panel.hidden;btn.textContent=panel.hidden?'Подробнее':'Скрыть';});
    $('logoutLink').addEventListener('click',e=>{e.preventDefault();logout();});
    async function init(){if(!guard())return;try{await loadStatuses();await loadOrders();}catch(err){notice(err.message,true);}}
    init();
})();