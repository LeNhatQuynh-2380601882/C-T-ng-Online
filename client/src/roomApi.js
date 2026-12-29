import axios from "axios";
import { HubConnectionBuilder } from "@microsoft/signalr";

export const preview = import.meta.env.DEV && new URLSearchParams(location.search).has("preview");

export async function request(player, path, data, search) {
  if (preview) {
    const { simulate } = await import("./roomPreview");
    return simulate(player, path, data);
  }
  const jwt = sessionStorage.getItem("jwt");
  try {
    const response = await axios({
      url: "/api" + path, method: data ? "post" : "get", data,
      params: { search }, timeout: 10000,
      headers: jwt ? { Authorization: "Bearer " + jwt } : {},
    });
    return response.data;
  } catch (e) {
    const status = e.response?.status;
    const message = e.response?.data?.error;
    if (status === 401) throw Error("Mật khẩu phòng không đúng.");
    if (status === 404) throw Error(path.endsWith("/invite") ? "Không tìm thấy người chơi." : "Phòng hoặc lời mời không còn tồn tại.");
    if (status === 409) throw Error("Phòng đã đầy hoặc trạng thái đã thay đổi.");
    if (status === 403) throw Error("Bạn không có quyền thực hiện thao tác này.");
    throw Error(message || "Không thể kết nối máy chủ. Đang thử kết nối lại.");
  }
}

// The hub announces group membership only. Read the actual players from REST.
export function watchRoom(code, refresh) {
  if (preview) {
    window.addEventListener("storage", refresh);
    return () => window.removeEventListener("storage", refresh);
  }
  // Room codes have six characters. Lobby membership changes trigger a list refresh.
  const group = code || "lobby";
  const hub = new HubConnectionBuilder().withUrl("/hubs/room").withAutomaticReconnect().build();
  const join = () => hub.invoke("JoinRoom", group).catch(refresh);
  hub.on("UserJoined", refresh);
  hub.on("UserLeft", refresh);
  hub.onreconnected(join);
  hub.start().then(join).catch(() => {}); // Polling continues if SignalR is unavailable.
  return () => {
    hub.off("UserJoined");
    hub.off("UserLeft");
    hub.invoke("LeaveRoom", group).catch(() => {}).finally(() => hub.stop());
  };
}
