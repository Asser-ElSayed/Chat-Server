'use strict';
const $ = id => document.getElementById(id);
const paths = {
    user:'M20 21v-2a8 6 0 0 0-16 0v2 M16 7a4 4 0 1 1-8 0 4 4 0 1 1 8 0',
    lock:'M6 10h12q2 0 2 2v8q0 2-2 2H6q-2 0-2-2v-8q0-2 2-2M7 10V7a5 5 0 1 1 10 0v3M12 15v2',
    eye:'M2 12Q12-4 22 12 12 28 2 12M15 12a3 3 0 1 1-6 0 3 3 0 1 1 6 0',
    mail:'M3 5h18v14H3zM3 6l9 7 9-7', arrow:'M4 12h16m-7-7 7 7-7 7',
    back:'M20 12H4m7-7-7 7 7 7', plus:'M12 4v16M4 12h16', close:'M5 5l14 14M5 19 19 5',
    users:'M15 21v-2a6 5 0 0 0-12 0v2M13 7a4 4 0 1 1-8 0 4 4 0 1 1 8 0M17 4q7 4 0 7M18 15q4 1 4 6',
    send:'M2 9 22 2l-7 20-4-9zM11 13 22 2', refresh:'M21 10A9 9 0 1 0 20 17M21 4v6h-6',
    logout:'M10 3H4v18h6M9 12h12m-5-5 5 5-5 5', search:'M17 10a7 7 0 1 1-14 0 7 7 0 1 1 14 0M15 15l6 6'
};
function icon(name) {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    const path = document.createElementNS(svg.namespaceURI, 'path');
    path.setAttribute('d', paths[name]);
    svg.setAttribute('viewBox', '0 0 24 24');
    svg.setAttribute('aria-hidden', 'true');
    svg.append(path);
    return svg;
}
document.querySelectorAll('[data-icon]').forEach(node => node.append(icon(node.dataset.icon)));
function el(tag, text, cls = '') {
    const node = document.createElement(tag);
    node.textContent = text;
    node.className = cls;
    return node;
}
function status(id, label, on) {
    if (id === 'connection') $('workspace').classList.toggle('offline', !on);
    $(id).textContent = label;
    $(id).classList.toggle('on', on);
}
let toast;
function notice(message) {
    $('notice').hidden = false;
    $('notice').textContent = message;
    clearTimeout(toast);
    toast = setTimeout(() => $('notice').hidden = true, 5000);
}
function friendly(e) {
    if (e.message.includes('FORBIDDEN')) return 'You no longer have access to this room.';
    if (e.message.includes('VALIDATION_FAILED')) return 'Check the message length and try again.';
    return e.publicMessage || 'Connection interrupted. Please try again.';
}
let session, hub, current, rooms = [], registering = false;
const states = new Map();
async function api(path, data, method = data ? 'POST' : 'GET') {
    const headers = {'Content-Type':'application/json'};
    if (session) headers.Authorization = 'Bearer ' + session.accessToken;
    const response = await fetch('/api/' + path, {method, headers, body: JSON.stringify(data), signal:AbortSignal.timeout(15000)});
    if (response.status === 401 && session) logout();
    if (response.status === 204) return;
    const result = await response.json().catch(() => ({}));
    if (!response.ok) {
        const reason = Object.values(result.errors || {}).flat()[0] || result.detail || result.message || result.title;
        throw Object.assign(new Error('Request failed'), {publicMessage:reason});
    }
    return result;
}
function logout() {
    sessionStorage.removeItem('relay');
    location.reload();
}
$('logout').onclick = logout;
$('toggle').onclick = () => {
    registering = !registering;
    $('heading').textContent = registering ? 'Create account' : 'Welcome back';
    $('subtitle').textContent = registering ? 'Join Relay to start chatting.' : 'Sign in to your Relay account.';
    $('emailLabel').hidden = $('email').disabled = !registering;
    $('email').required = registering;
    $('username').maxLength = registering ? 64 : 254;
    $('userLabel').textContent = registering ? 'Username' : 'Username or email';
    $('username').placeholder = registering ? 'Letters, numbers and underscores' : 'Enter your username or email';
    $('password').autocomplete = registering ? 'new-password' : 'current-password';
    $('password').minLength = registering ? 8 : 1;
    $('password').placeholder = registering ? 'At least 8 characters' : 'Enter your password';
    $('submit').firstElementChild.textContent = registering ? 'Create account' : 'Sign in';
    $('toggle').previousElementSibling.textContent = registering ? 'Already registered?' : 'New to Relay?';
    $('toggle').textContent = registering ? 'Sign in' : 'Create account';
    $('authError').textContent = '';
};
$('reveal').onclick = () => {
    const show = $('password').type === 'password';
    $('password').type = show ? 'text' : 'password';
    $('reveal').setAttribute('aria-label', show ? 'Hide password' : 'Show password');
};
$('auth').onsubmit = async e => {
    e.preventDefault();
    $('authError').textContent = '';
    $('submit').disabled = true;
    const username = $('username').value.trim(), password = $('password').value;
    try {
        const auth = registering
            ? await api('auth/register', {username, password, email:$('email').value.trim()})
            : await api('auth/login', {usernameOrEmail:username, password});
        $('auth').reset();
        sessionStorage.setItem('relay', JSON.stringify(auth));
        await launch(auth);
    } catch (error) { $('authError').textContent = friendly(error); }
    finally { $('submit').disabled = false; }
};
function renderRooms() {
    const list = $('rooms');
    list.replaceChildren();
    for (const room of rooms) {
        if (!room.name.toLowerCase().includes($('filter').value.toLowerCase())) continue;
        const button = el('button', '', room.id === current?.id ? 'active' : '');
        button.append(icon('lock'), el('span',room.name));
        button.onclick = () => select(room);
        list.append(button);
    }
    if (!list.children.length) list.append(el('p',rooms.length ? 'No matching rooms.' : 'No rooms yet. Create one or refresh after an invitation.'));
}
$('filter').oninput = renderRooms;
async function refresh(preferred) {
    rooms = await api('rooms');
    for (const id of states.keys()) if (!rooms.some(r => r.id === id)) states.delete(id);
    const target = rooms.find(r => r.id === (preferred || current?.id));
    if (target || current || (innerWidth > 760 && rooms.length)) await select(target || rooms[0]);
    else renderRooms();
}
$('refresh').onclick = () => refresh().then(() => notice('Rooms refreshed.')).catch(e => notice(friendly(e)));
$('back').onclick = () => select(null);
async function select(room) {
    const old = current;
    if (old) old.draft = $('text').value;
    if (room && !states.has(room.id))
        states.set(room.id, {...room, messages:[], pending:new Map(), draft:''});
    current = room ? states.get(room.id) : null;
    $('workspace').classList.toggle('open', !!current);
    $('chat').hidden = !current;
    $('start').hidden = !!current;
    renderRooms();
    if (old && old !== current && hub.state === 'Connected')
        hub.invoke('LeaveRoom', old.id).catch(() => {});
    if (!current) return;
    $('title').textContent = current.name;
    $('text').value = current.draft;
    $('send').disabled = !!current.sending;
    $('feed').replaceChildren();
    current.messages.forEach(appendMessage);
    if (!current.messages.length) $('feed').append(el('p','No messages yet. Say hello!'));
    $('feed').scrollTop = $('feed').scrollHeight;
    await sync(current);
}
function appendMessage(m) {
    const mine = session.user.id === m.senderId;
    const article = el('article', '', mine ? 'mine' : '');
    const time = new Date(m.createdAt).toLocaleString([], {month:'short',day:'numeric',hour:'2-digit',minute:'2-digit'});
    article.append(el('small', (mine ? 'You' : m.senderUsername) + ' · ' + time), el('p',m.content));
    $('feed').append(article);
}
function merge(room, messages) {
    for (const m of messages)
        if (m.sequenceNumber > room.messages.length) room.pending.set(m.sequenceNumber, m);
    const feed = $('feed');
    let scroll = feed.scrollHeight - feed.scrollTop - feed.clientHeight < 100;
    while (room.pending.has(room.messages.length + 1)) {
        const m = room.pending.get(room.messages.length + 1);
        room.messages.push(m);
        room.pending.delete(m.sequenceNumber);
        if (current === room) {
            if (room.messages.length === 1) feed.replaceChildren();
            appendMessage(m);
            if (m.senderId === session.user.id) scroll = true;
        }
    }
    if (current === room && scroll) feed.scrollTop = feed.scrollHeight;
    if (room.pending.size && !room.gap)
        room.gap = setTimeout(() => {
            room.gap = null;
            if (current === room && room.pending.size) sync(room);
        }, 2000);
}
async function sync(room) {
    if (!room || hub.state !== 'Connected') return;
    if (room.loading) { room.again = true; return; }
    room.loading = true;
    try {
        let page;
        do {
            page = await hub.invoke('Reconnect',room.id,room.messages.length);
            merge(room,page.messages);
        } while (page.hasMore && room === current);
    } catch (error) {
        if (room !== current) return;
        notice(friendly(error));
        if (/FORBIDDEN|NOT_FOUND/.test(error.message)) {
            states.delete(room.id);
            rooms = rooms.filter(r => r.id !== room.id);
            select(null);
        } else {
            setTimeout(() => { if (current === room) sync(room); }, 3000);
        }
    } finally {
        room.loading = false;
        if (room.again && room === current) { room.again = false; sync(room); }
    }
}
$('text').onkeydown = e => {
    if (e.key === 'Enter' && !e.shiftKey && !e.isComposing) {
        e.preventDefault();
        $('compose').requestSubmit();
    }
};
$('compose').onsubmit = async e => {
    e.preventDefault();
    const room = current, content = $('text').value.trim();
    if (!room || room.sending || !content) return;
    const request = room.failed?.content === content ? room.failed :
        {roomId:room.id,clientMessageId:crypto.randomUUID(),content};
    room.sending = $('send').disabled = true;
    try {
        for (let attempt = 0; ; attempt++) {
            let timeout;
            try {
                const ack = await Promise.race([
                    hub.invoke('SendMessage',request),
                    new Promise((_,reject) => timeout = setTimeout(() => reject(new Error('Timeout')),10000))
                ]);
                room.failed = null;
                if (room === current && $('text').value.trim() === content) $('text').value = '';
                if (room.draft.trim() === content) room.draft = '';
                if (room === current && room.messages.length < ack.sequenceNumber) await sync(room);
                break;
            } catch (error) {
                if (attempt >= 3 || /FORBIDDEN|VALIDATION_FAILED|NOT_FOUND/.test(error.message)) throw error;
                await new Promise(resolve => setTimeout(resolve, 500 * 2 ** attempt));
            } finally { clearTimeout(timeout); }
        }
    } catch (error) {
        room.failed = request;
        notice(friendly(error) + ' Resend the same text to retry safely.');
    } finally {
        room.sending = false;
        if (room === current) { $('send').disabled = false; $('text').focus(); }
    }
};
$('close').onclick = () => $('modal').close();
function openDialog(title, label, action, callback) {
    $('modalTitle').textContent = title;
    $('prompt').textContent = label;
    $('value').value = '';
    $('value').maxLength = action === 'Add member' ? 64 : 128;
    $('confirm').textContent = action;
    $('modalError').textContent = '';
    $('members').replaceChildren();
    $('action').hidden = !callback;
    $('action').onsubmit = async event => {
        event.preventDefault();
        $('confirm').disabled = true;
        $('modalError').textContent = '';
        try { await callback($('value').value.trim()); }
        catch (error) { $('modalError').textContent = friendly(error); }
        finally { $('confirm').disabled = false; }
    };
    $('modal').showModal();
    if (callback) $('value').focus();
}
document.querySelectorAll('.new').forEach(button => button.onclick = () =>
    openDialog('New room','Room name','Create room',async name => {
        const created = await api('rooms',{name});
        $('modal').close();
        $('filter').value = '';
        await refresh(created.id);
    }));
$('people').onclick = async () => {
    const room = current;
    const path = 'rooms/' + room.id + '/members';
    async function loadMembers() {
        const members = await api(path);
        $('members').replaceChildren();
        const copy = el('button','Copy room ID');
        copy.onclick = async () => {
            try { await navigator.clipboard.writeText(room.id); copy.textContent = 'Copied'; }
            catch { copy.textContent = room.id; }
        };
        $('members').append(copy);
        for (const member of members) {
            const row = el('div','','row');
            const self = member.id === session.user.id;
            row.append(el('span',member.username + (self ? ' (you)' : '')));
            if (member.id === room.ownerId) row.append(el('small','Owner'));
            else if (self || room.isOwner) {
                const remove = el('button',self ? 'Leave room' : 'Remove','danger');
                remove.onclick = async () => {
                    if (!confirm(self ? 'Leave this room?' : 'Remove ' + member.username + '?')) return;
                    try {
                        await api(path + '/' + member.id,undefined,'DELETE');
                        if (self) { $('modal').close(); await refresh(); }
                        else await loadMembers();
                    } catch (e) { $('modalError').textContent = friendly(e); }
                };
                row.append(remove);
            }
            $('members').append(row);
        }
    }
    openDialog('Members','Username','Add member',room.isOwner && (async username => {
        await api(path,{username});
        $('value').value = '';
        await loadMembers();
    }));
    try { await loadMembers(); } catch (e) { $('modalError').textContent = friendly(e); }
};
async function launch(auth) {
    session = auth;
    const remaining = Date.parse(auth.expiresAt) - Date.now();
    if (remaining <= 0) return logout();
    if (remaining < 2147483647) setTimeout(logout, remaining);
    $('welcome').hidden = true;
    $('workspace').hidden = false;
    $('profile').textContent = auth.user.username[0].toUpperCase();
    $('handle').textContent = auth.user.username;
    hub = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/chat',{accessTokenFactory:() => session.accessToken,
            transport:signalR.HttpTransportType.WebSockets,skipNegotiation:true})
        .configureLogging(signalR.LogLevel.None)
        .withAutomaticReconnect({nextRetryDelayInMilliseconds:ctx => Math.min(10000,500 * 2 ** ctx.previousRetryCount)})
        .build();
    hub.on('ReceiveMessage',m => {
        if (m.roomId === current?.id) merge(current,[m]);
    });
    hub.onreconnecting(() => status('connection','Reconnecting',false));
    hub.onreconnected(() => { status('connection','Connected',true); sync(current); });
    hub.onclose(() => setTimeout(connect,1500));
    async function connect() {
        status('connection','Connecting',false);
        try {
            await hub.start();
            status('connection','Connected',true);
            await sync(current);
        } catch {
            status('connection','Offline · retrying',false);
            setTimeout(connect,3000);
        }
    }
    await connect();
    try { await refresh(); } catch (error) { notice(friendly(error)); }
}
const saved = sessionStorage.getItem('relay');
if (saved) launch(JSON.parse(saved));
else fetch('/health').then(r => status('health',r.ok ? 'Server online' : 'Server unavailable',r.ok))
    .catch(() => status('health','Server unavailable',false));
