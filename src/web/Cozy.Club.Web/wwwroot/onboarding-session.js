window.cozyOnboarding = {
  async register(registration) {
    const token = document.querySelector('input[name="__RequestVerificationToken"]');
    if (!token) return 400;
    try {
      const response = await fetch("/account/register", {
        method: "POST",
        credentials: "same-origin",
        headers: {
          "Content-Type": "application/json",
          "RequestVerificationToken": token.value
        },
        body: JSON.stringify(registration)
      });
      return response.status;
    } catch {
      return 503;
    }
  }
};
