import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      "/api": "http://localhost:5227",
      "/hubs": { target: "http://localhost:5227", ws: true },
    },
  },
  build: {
    rollupOptions: { input: ["index.html", "demo.html"] },
  },
});
