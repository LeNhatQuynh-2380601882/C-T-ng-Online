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
  const [player, setPlayer] = useState(() => sessionStorage.getItem("jwt") && JSON.parse(sessionStorage.getItem("player")));
  function logout() {
    sessionStorage.removeItem("jwt");
    sessionStorage.removeItem("player");
    setPlayer(null);
    window.location.hash = "login";
  }

  const [active, setActive] = useState(currentPage);

  useEffect(() => {
    const navigate = () => setActive(currentPage());
    window.addEventListener("hashchange", navigate);
    return () => window.removeEventListener("hashchange", navigate);
  }, []);

  if (!player) {
    return <AuthPage onLogin={({ token, jwt, accessToken, username, userId }) => {
      const value = token || jwt || accessToken;
      if (value) sessionStorage.setItem("jwt", value);
      if (value) sessionStorage.setItem("player", JSON.stringify({ username, userId }));
      setPlayer({ username, userId });
      window.location.hash = "rooms";
    }} />;
  }

  return (
    <main className="club">
      <header><h1><span>帥</span> Cờ Tướng Online</h1>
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
      </nav></header>
      {active.href === "#rooms" ? <RoomsPage player={player} /> : <section>
        <h2>{active.title}</h2>
        <PlaceholderPage />
      </section>}
    </main>
  );
}
