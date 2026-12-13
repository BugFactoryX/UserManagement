window.postSignIn = (url, user, pass, returnUrl) => {
    const token = document.querySelector('#sign-in-token input');
    if (!token?.name || !token.value) {
        throw new Error('The sign-in token is unavailable.');
    }

    const form = document.createElement('form');
    form.method = 'POST';
    form.action = url + (returnUrl ? '?returnUrl=' + encodeURIComponent(returnUrl) : '');
    const u = document.createElement('input');
    u.type = 'hidden';
    u.name = 'UserName';
    u.value = user ?? '';
    form.appendChild(u);
    const p = document.createElement('input');
    p.type = 'hidden';
    p.name = 'Password';
    p.value = pass ?? '';
    form.appendChild(p);
    form.appendChild(token.cloneNode());
    document.body.appendChild(form);
    form.submit();
};
