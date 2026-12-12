export default function RoomsPage() {
  function openPreview(event) {
    event.preventDefault();
    window.location.hash = "#game";
  }

  return (
    <form onSubmit={openPreview}>
      <label htmlFor="room">Mã phòng</label>
      <div className="controls">
        <input
          id="room"
          defaultValue="101"
          placeholder="Nhập mã phòng (VD: 101)"
        />
        <button type="submit">Vào phòng</button>
      </div>
      <p>Bản xem thử chưa kết nối máy chủ.</p>
    </form>
  );
}
