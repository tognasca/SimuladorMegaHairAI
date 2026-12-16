// Blazor removes this element on approval, navigation or cancellation.
customElements.define("mh-pix", class extends HTMLElement {
    connectedCallback() {
        this.started = Date.now();
        this.lastRemote = this.started;
        this.visibility = () => {
            clearTimeout(this.timer);
            if (!document.hidden) {
                this.check(true);
                this.schedule();
            }
        };
        document.addEventListener("visibilitychange", this.visibility);
        this.schedule();
    }

    disconnectedCallback() {
        clearTimeout(this.timer);
        document.removeEventListener("visibilitychange", this.visibility);
    }

    check(remote) {
        if (document.hidden || !this.isConnected) return;
        const button = this.querySelector(remote ? "button:not([hidden])" : "button[hidden]");
        if (!button || button.disabled) return;
        if (remote) this.lastRemote = Date.now();
        button.click();
    }

    schedule() {
        if (document.hidden || !this.isConnected) return;
        const firstMinute = Date.now() - this.started < 60000;
        this.timer = setTimeout(() => {
            // Fallback when the payment notification has not arrived.
            this.check(Date.now() - this.lastRemote >= (firstMinute ? 15000 : 60000));
            this.schedule();
        }, firstMinute ? 3000 : 15000);
    }
});
