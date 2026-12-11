(async () => {
  async function waitFor(check, message) {
    const deadline = Date.now() + 30_000;
    do {
      const result = check();
      if (result) return result;
      await new Promise(resolve => setTimeout(resolve, 100));
    } while (Date.now() < deadline);
    throw new Error(document.querySelector('.error')?.textContent || message);
  }
  let failure = null;
  try {
    await window.__TAURI__.event.emit('native-smoke-stage', 'Waiting for fixture deck');
    const deck = await waitFor(() => document.querySelector('.deckhead .link'), 'Fixture deck did not render');
    deck.click();
    await window.__TAURI__.event.emit('native-smoke-stage', 'Opening deck export');
    const copy = await waitFor(() => document.querySelector('.dialog.actions button'), 'Export dialog did not open');
    copy.click();
    await window.__TAURI__.event.emit('native-smoke-stage', 'Waiting for clipboard export');
    await waitFor(() => !document.querySelector('.dialog.actions'), 'Clipboard export did not finish');
  } catch (error) {
    failure = String(error);
  }
  await window.__TAURI__.event.emit('native-smoke-finished', failure);
})();
