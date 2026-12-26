export interface DialogChoice<T> {
  label: string;
  value: T;
}

/** Conversation box with selectable answers (mouse, keyboard 1-4 / arrows + Enter, gamepad). */
export class Dialog {
  private box: HTMLElement;
  private resolve: ((v: unknown) => void) | null = null;
  private choices: { btn: HTMLButtonElement; value: unknown }[] = [];
  private focus = 0;
  private openedAt = 0;

  constructor(ui: HTMLElement) {
    this.box = document.createElement("div");
    this.box.id = "dialog";
    this.box.className = "panel hidden";
    ui.appendChild(this.box);
    window.addEventListener("keydown", (e) => {
      if (!this.resolve) return;
      if (performance.now() - this.openedAt < 250) return;
      const n = Number(e.key);
      if (n >= 1 && n <= this.choices.length) this.pick(n - 1);
      else if (e.code === "ArrowDown" || e.code === "KeyS") this.move(1);
      else if (e.code === "ArrowUp" || e.code === "KeyW") this.move(-1);
      else if (e.code === "Enter" || e.code === "Space" || e.code === "KeyE") this.pick(this.focus);
    });
  }

  get isOpen() {
    return this.resolve !== null;
  }

  show<T>(speaker: string, text: string, choices: DialogChoice<T>[] = [{ label: "OK", value: undefined as T }]): Promise<T> {
    if (this.resolve) this.close(undefined);
    this.openedAt = performance.now();
    this.box.classList.remove("hidden");
    this.box.innerHTML = `<div class="speaker">${speaker}</div><div class="text">${text}</div>`;
    const list = document.createElement("div");
    list.className = "choices";
    this.box.appendChild(list);
    this.choices = choices.map((c, i) => {
      const btn = document.createElement("button");
      btn.className = "btn small";
      btn.innerHTML = `<span class="key">${i + 1}</span>${c.label}`;
      btn.onclick = () => this.pick(i);
      list.appendChild(btn);
      return { btn, value: c.value };
    });
    this.focus = 0;
    this.highlight();
    return new Promise<T>((res) => {
      this.resolve = res as (v: unknown) => void;
    });
  }

  private highlight() {
    this.choices.forEach((c, i) => c.btn.classList.toggle("focus", i === this.focus));
  }

  move(d: number) {
    if (!this.choices.length) return;
    this.focus = (this.focus + d + this.choices.length) % this.choices.length;
    this.highlight();
  }

  pick(i: number) {
    if (!this.resolve || performance.now() - this.openedAt < 250) return;
    const c = this.choices[i];
    if (!c) return;
    this.close(c.value);
  }

  confirmFocused() {
    this.pick(this.focus);
  }

  private close(value: unknown) {
    const r = this.resolve;
    this.resolve = null;
    this.box.classList.add("hidden");
    r?.(value);
  }
}
