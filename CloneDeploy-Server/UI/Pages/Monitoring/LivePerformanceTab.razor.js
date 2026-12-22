export function visible(element) {
    return element?.isConnected === true && !document.hidden && element.getClientRects().length > 0;
}
