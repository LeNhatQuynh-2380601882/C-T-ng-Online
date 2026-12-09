// Khởi tạo bàn cờ 10 hàng x 9 cột chuẩn (Chữ hoa: Đỏ, Chữ thường: Đen)
// R: Xe, N: Mã, B: Tượng, A: Sĩ, K: Tướng, C: Pháo, P: Tốt
function createInitialBoard() {
  return [
    ['r', 'n', 'b', 'a', 'k', 'a', 'b', 'n', 'r'],
    ['.', '.', '.', '.', '.', '.', '.', '.', '.'],
    ['.', 'c', '.', '.', '.', '.', '.', 'c', '.'],
    ['p', '.', 'p', '.', 'p', '.', 'p', '.', 'p'],
    ['.', '.', '.', '.', '.', '.', '.', '.', '.'],
    ['.', '.', '.', '.', '.', '.', '.', '.', '.'],
    ['P', '.', 'P', '.', 'P', '.', 'P', '.', 'P'],
    ['.', 'C', '.', '.', '.', '.', '.', 'C', '.'],
    ['.', '.', '.', '.', '.', '.', '.', '.', '.'],
    ['R', 'N', 'B', 'A', 'K', 'A', 'B', 'N', 'R']
  ];
}

// Kiểm tra nước đi hợp lệ (Khung cơ bản để team phát triển tiếp từng quân)
function isValidMove(board, from, to, turn) {
  const piece = board[from.r][from.c];
  if (piece === '.') return false;

  // Kiểm tra đúng lượt (Đỏ đi chữ hoa, Đen đi chữ thường)
  const isRedPiece = piece === piece.toUpperCase();
  if ((turn === 'RED' && !isRedPiece) || (turn === 'BLACK' && isRedPiece)) {
    return false;
  }

  // Không được ăn quân cùng màu
  const target = board[to.r][to.c];
  if (target !== '.') {
    const isTargetRed = target === target.toUpperCase();
    if (isRedPiece === isTargetRed) return false;
  }

  // TODO: Bổ sung luật chi tiết cho từng quân (Xe, Pháo, Mã, Tượng, Sĩ, Tướng, Tốt)
  return true;
}

module.exports = { createInitialBoard, isValidMove };
