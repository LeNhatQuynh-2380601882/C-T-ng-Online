import { useEffect, useState } from "react";
import RoomsPage from "./pages/RoomsPage";
import PlaceholderPage from "./pages/PlaceholderPage";
import AuthPage from "./pages/AuthPage";
import "../style.css";
import "./auth.css";

const pages = [
  { href: "#home", title: "Trang chủ" },
  { href: "#rooms", title: "Phòng chơi" },
  { href: "#game", title: "Ván cờ" },
  { href: "#saved", title: "Ván đã lưu" },
];

function currentPage() {
  return pages.find((page) => page.href === window.location.hash) ?? pages[0];
}

export default function App() {
  const [signedIn, setSignedIn] = useState(() => !!sessionStorage.getItem("jwt"));
  function logout() {
    sessionStorage.removeItem("jwt");
    setSignedIn(false);
    window.location.hash = "login";
  }

  const [active, setActive] = useState(currentPage);

  useEffect(() => {
    const navigate = () => setActive(currentPage());
    window.addEventListener("hashchange", navigate);
    return () => window.removeEventListener("hashchange", navigate);
  }, []);

  if (!signedIn) {
    return <AuthPage onLogin={({ token, jwt, accessToken }) => {
      const value = token || jwt || accessToken;
      if (value) sessionStorage.setItem("jwt", value);
      setSignedIn(true);
      window.location.hash = "rooms";
    }} />;
  }

  return (
    <main>
      <h1>Cờ Tướng Online</h1>
      <nav aria-label="Điều hướng chính">
        {pages.map((page) => (
          <a
            key={page.href}
            href={page.href}
            aria-current={page === active ? "page" : undefined}
          >
            {page.title}
          </a>
        ))}
        <button onClick={logout}>Đăng xuất</button>
      </nav>
      <section>
        <h2>{active.title}</h2>
        {active.href === "#rooms" ? <RoomsPage /> : <PlaceholderPage />}
      </section>
    </main>
  );
}
