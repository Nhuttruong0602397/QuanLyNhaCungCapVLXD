const passwordFields = document.querySelectorAll(
    'input[type="password"][name="password" i], input[type="password"][name="confirmPassword" i]'
);

for (const [index, input] of passwordFields.entries()) {
    const wrapper = document.createElement('div');
    wrapper.className = 'password-field';
    if (input.classList.contains('mb-3')) {
        input.classList.remove('mb-3');
        wrapper.classList.add('mb-3');
    }

    input.id ||= `password-field-${index + 1}`;
    input.before(wrapper);
    wrapper.append(input);

    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'password-toggle';
    button.setAttribute('aria-controls', input.id);

    const icon = document.createElement('span');
    icon.className = 'password-eye';
    icon.setAttribute('aria-hidden', 'true');
    button.append(icon);
    wrapper.append(button);

    const updateLabel = () => {
        const label = input.type === 'password' ? 'Hiện mật khẩu' : 'Ẩn mật khẩu';
        button.setAttribute('aria-label', label);
        button.title = label;
    };
    updateLabel();

    button.addEventListener('click', () => {
        input.type = input.type === 'password' ? 'text' : 'password';
        updateLabel();
    });
}

const notificationBell = document.querySelector('a[data-notification-count-url]');
if (notificationBell?.dataset.notificationCountUrl) {
    let checkingNotifications = false;
    async function refreshNotificationCount() {
        if (document.hidden || checkingNotifications) return;
        checkingNotifications = true;
        try {
            const response = await fetch(notificationBell.dataset.notificationCountUrl, { cache: 'no-store' });
            if (!response.ok || response.redirected) return;
            const count = await response.json();
            notificationBell.setAttribute('aria-label', `Thông báo chưa đọc: ${count}`);
            let badge = notificationBell.querySelector('b');
            if (count > 0) {
                if (!badge) {
                    badge = document.createElement('b');
                    notificationBell.append(badge);
                }
                badge.textContent = count > 99 ? '99+' : count;
            } else {
                badge?.remove();
            }
        } catch {
            // Keep the last count until the next refresh.
        } finally {
            checkingNotifications = false;
        }
    }
    window.setInterval(refreshNotificationCount, 10000);
    document.addEventListener('visibilitychange', refreshNotificationCount);
}
