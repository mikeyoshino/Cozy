window.cozyDialog = {
  open(dialog) {
    dialog.oncancel = event => {
      event.preventDefault();
      dialog.querySelector("[data-dialog-cancel]").click();
    };
    dialog.showModal();
  },
  close(dialog) {
    dialog.close();
  }
};
