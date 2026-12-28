import { useEffect, useState } from "react";
import RoomsPage from "./pages/RoomsPage";
import PlaceholderPage from "./pages/PlaceholderPage";
import "../style.css";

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
  const [active, setActive] = useState(currentPage);

  useEffect(() => {
    const navigate = () => setActive(currentPage());
    window.addEventListener("hashchange", navigate);
    return () => window.removeEventListener("hashchange", navigate);
  }, []);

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
      </nav>
      <section>
        <h2>{active.title}</h2>
        {active.href === "#rooms" ? <RoomsPage /> : <PlaceholderPage />}
      </section>
    </main>
  );
}
