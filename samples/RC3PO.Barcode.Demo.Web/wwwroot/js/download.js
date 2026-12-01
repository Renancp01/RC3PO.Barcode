// Blazor marshals byte[] as Uint8Array, so binary outputs (PNG, PDF) need no base64 round trip.
window.downloadFile = (fileName, mimeType, bytes) => {
    const url = URL.createObjectURL(new Blob([bytes], { type: mimeType }));
    const a = document.createElement("a");
    a.href = url;
    a.download = fileName;
    a.click();
    URL.revokeObjectURL(url);
};
