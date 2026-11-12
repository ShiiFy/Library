const uuid = /\b[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}\b/gi;

export function notificationText(message) {
    return String(message ?? "")
        .replace(uuid, "")
        .replace(/Your reservation\s+is ready until/i, "Ваша бронь готова к получению до")
        .replace(/Loan\s+is due at/i, "Срок возврата книги")
        .replace(/Payment\s+succeeded\./i, "Платёж выполнен.")
        .replace(/Payment\s+failed\./i, "Платёж отклонён.")
        .replace(/Fine\s+was charged:/i, "Начислен штраф")
        .replace(/\s{2,}/g, " ")
        .trim();
}
