// Общие запросы к API и меню. JWT хранится в localStorage.

function currentUser() {
  try {
    return JSON.parse(localStorage.getItem("user") || "null");
  } catch {
    return null;
  }
}

function money(value) {
  return Number(value).toFixed(2);
}

function el(tag, className, text) {
  const node = document.createElement(tag);
  if (className) {
    node.className = className;
  }
  if (text !== undefined && text !== null) {
    node.textContent = text;
  }
  return node;
}

function showMessage(node, text, isError) {
  if (!node) {
    return;
  }
  node.hidden = !text;
  node.textContent = text || "";
  node.classList.toggle("error", Boolean(isError));
}

function errorMessage(data, fallback) {
  if (!data) {
    return fallback || "Request failed.";
  }
  if (typeof data.message === "string") {
    return data.message;
  }
  if (Array.isArray(data.errors)) {
    return data.errors.join(" ");
  }
  if (data.errors && typeof data.errors === "object") {
    return Object.values(data.errors).flat().join(" ");
  }
  if (typeof data.title === "string") {
    return data.title;
  }
  return fallback || "Request failed.";
}

async function api(path, options = {}) {
  const headers = {};
  if (options.body !== undefined) {
    headers["Content-Type"] = "application/json";
  }
  const token = localStorage.getItem("token");
  if (token) {
    headers.Authorization = `Bearer ${token}`;
  }

  return send(path, {
    method: options.method || "GET",
    headers,
    body: options.body !== undefined ? JSON.stringify(options.body) : undefined
  });
}

async function apiForm(path, formData) {
  const headers = {};
  const token = localStorage.getItem("token");
  if (token) {
    headers.Authorization = `Bearer ${token}`;
  }

  return send(path, { method: "POST", headers, body: formData });
}

async function send(path, options) {
  const token = localStorage.getItem("token");
  const response = await fetch(path, options);

  if (response.status === 401 && token) {
    localStorage.removeItem("token");
    localStorage.removeItem("user");
    location.href = "/login.html";
    throw new Error("Please log in again.");
  }

  const text = await response.text();
  let data = null;
  if (text) {
    try {
      data = JSON.parse(text);
    } catch {
      data = { message: text };
    }
  }
  if (!response.ok) {
    throw new Error(errorMessage(data, response.statusText));
  }
  return data;
}

function setupNav() {
  const user = currentUser();
  const isAdmin = Boolean(user?.roles?.includes("Admin"));
  document.querySelectorAll("[data-auth]").forEach((node) => {
    node.hidden = !user;
  });
  document.querySelectorAll("[data-guest]").forEach((node) => {
    node.hidden = Boolean(user);
  });
  document.querySelectorAll("[data-admin]").forEach((node) => {
    node.hidden = !isAdmin;
  });
  document.querySelectorAll("[data-user]").forEach((node) => {
    node.textContent = user ? user.email : "";
  });
  document.querySelectorAll("[data-logout]").forEach((button) => {
    button.addEventListener("click", () => {
      localStorage.removeItem("token");
      localStorage.removeItem("user");
      location.href = "/";
    });
  });

  const page = location.pathname.endsWith("/") ? "index.html" : location.pathname.split("/").pop();
  document.querySelectorAll("nav a").forEach((link) => {
    const href = link.getAttribute("href") || "";
    const target = href === "/" ? "index.html" : href.split("/").pop();
    link.classList.toggle("active", target === page);
  });
}

document.addEventListener("DOMContentLoaded", setupNav);
