// What only the browser can do for an account: passkeys, and cutting a picture square.

const toBytes = text => Uint8Array.from(atob(text.replace(/-/g, "+").replace(/_/g, "/")), letter => letter.charCodeAt(0));

const toText = buffer => buffer
    ? btoa(String.fromCharCode(...new Uint8Array(buffer))).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "")
    : null;

// Written out by hand, as not every browser and password manager has the conversions of the standard.
const described = (credential, response) => JSON.stringify({
    id: credential.id,
    rawId: toText(credential.rawId),
    type: credential.type,
    authenticatorAttachment: credential.authenticatorAttachment,
    clientExtensionResults: credential.getClientExtensionResults(),
    response,
});

const known = list => (list ?? []).map(one => ({ ...one, id: toBytes(one.id) }));

// Null when the user thought better of it, or nothing could be used.
async function unlessRefused(ask) {
    try {
        return await ask();
    } catch (error) {
        if (error.name === "NotAllowedError" || error.name === "AbortError") {
            return null;
        }
        throw error;
    }
}

export function createPasskey(json) {
    return unlessRefused(async () => {
        const options = JSON.parse(json);
        const credential = await navigator.credentials.create({
            publicKey: {
                ...options,
                challenge: toBytes(options.challenge),
                user: { ...options.user, id: toBytes(options.user.id) },
                excludeCredentials: known(options.excludeCredentials),
            },
        });
        return described(credential, {
            clientDataJSON: toText(credential.response.clientDataJSON),
            attestationObject: toText(credential.response.attestationObject),
            transports: credential.response.getTransports?.() ?? [],
        });
    });
}

export function usePasskey(json) {
    return unlessRefused(async () => {
        const options = JSON.parse(json);
        const credential = await navigator.credentials.get({
            publicKey: { ...options, challenge: toBytes(options.challenge), allowCredentials: known(options.allowCredentials) },
        });
        return described(credential, {
            clientDataJSON: toText(credential.response.clientDataJSON),
            authenticatorData: toText(credential.response.authenticatorData),
            signature: toText(credential.response.signature),
            userHandle: toText(credential.response.userHandle),
        });
    });
}

export function hasPasskeys() {
    return !!window.PublicKeyCredential;
}

// The chosen picture, its middle cut square and made small, or null when it is not a picture.
export async function square(input) {
    const file = input.files?.[0];
    input.value = "";
    if (!file) {
        return null;
    }

    let image;
    try {
        image = await createImageBitmap(file, { imageOrientation: "from-image" });
    } catch {
        return null;
    }

    const side = Math.min(image.width, image.height);
    const canvas = document.createElement("canvas");
    canvas.width = canvas.height = Math.max(16, Math.min(256, side));
    const drawing = canvas.getContext("2d");
    drawing.fillStyle = "#fff";
    drawing.fillRect(0, 0, canvas.width, canvas.height);
    drawing.imageSmoothingQuality = "high";
    drawing.drawImage(image, (image.width - side) / 2, (image.height - side) / 2, side, side, 0, 0, canvas.width, canvas.height);
    image.close();
    const made = await new Promise(done => canvas.toBlob(done, "image/jpeg", 0.85));
    return made ? new Uint8Array(await made.arrayBuffer()) : null;
}
