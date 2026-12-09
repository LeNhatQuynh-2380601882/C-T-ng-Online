const socket = io('http://localhost:3000');
let mySide = null;
let currentRoom = null;
let selectedCell = null;

const PIECE_NAMES = {
  'R': 'Xe', 'N': 'Mã', 'B': 'Tượng', 'A': 'Sĩ', 'K': 'Tướng', 'C': 'Pháo', 'P': 'Tốt',
  'r': 'Xe', 'n': 'Mã', 'b': 'Tượng', 'a': 'Sĩ', 'k': 'Tướng', 'c': 'Pháo', 'p': 'Tốt'
};

function joinRoom() {
  const roomId = document.getElementById('roomInput').value.trim();
  if (roomId) socket.emit('join_room', roomId);
}

socket.on('joined', ({ side, room }) => {
  mySide = side;
  currentRoom = room;
  alert(`Bạn cầm quân: ${side === 'RED' ? 'ĐỎ (Đi trước)' : 'ĐEN (Đi sau)'}`);
});

socket.on('update_game', (room) => {
  currentRoom = room;
  document.getElementById('statusText').innerText =
    `Phòng: ${room.id} | Trạng thái: ${room.status} | Lượt: ${room.turn} | Bạn là: ${mySide}`;
  renderBoard(room.board);
});

socket.on('error_msg', (msg) => alert(msg));

function renderBoard(board) {
  const boardEl = document.getElementById('board');
  boardEl.innerHTML = '';

  for (let r = 0; r < 10; r++) {
    for (let c = 0; c < 9; c++) {
      const cell = document.createElement('div');
      cell.className = 'cell';
      if (selectedCell && selectedCell.r === r && selectedCell.c === c) {
        cell.classList.add('selected');
      }

      const code = board[r][c];
      if (code !== '.') {
        const piece = document.createElement('div');
        const isRed = code === code.toUpperCase();
        piece.className = `piece ${isRed ? 'red' : 'black'}`;
        piece.innerText = PIECE_NAMES[code];
        cell.appendChild(piece);
      }

      cell.onclick = () => onCellClick(r, c);
      boardEl.appendChild(cell);
    }
  }
}

function onCellClick(r, c) {
  if (!currentRoom || currentRoom.turn !== mySide) return;

  if (!selectedCell) {
    if (currentRoom.board[r][c] !== '.') {
      selectedCell = { r, c };
      renderBoard(currentRoom.board);
    }
  } else {
    socket.emit('make_move', {
      roomId: currentRoom.id,
      from: selectedCell,
      to: { r, c }
    });
    selectedCell = null;
  }
}
