// The folder of the library is named for its version, so that no browser keeps an older copy in its place.
import hljs from "./vendor/highlight-11.13.0/highlight.min.js";
import cmake from "./vendor/highlight-11.13.0/languages/cmake.min.js";
import dart from "./vendor/highlight-11.13.0/languages/dart.min.js";
import dockerfile from "./vendor/highlight-11.13.0/languages/dockerfile.min.js";
import dos from "./vendor/highlight-11.13.0/languages/dos.min.js";
import fsharp from "./vendor/highlight-11.13.0/languages/fsharp.min.js";
import nginx from "./vendor/highlight-11.13.0/languages/nginx.min.js";
import powershell from "./vendor/highlight-11.13.0/languages/powershell.min.js";
import protobuf from "./vendor/highlight-11.13.0/languages/protobuf.min.js";

for (const [name, language] of Object.entries({ cmake, dart, dockerfile, dos, fsharp, nginx, powershell, protobuf })) {
    hljs.registerLanguage(name, language);
}

// Markup of spans around the escaped text, or null where the language is not known.
export function highlight(code, language) {
    return hljs.getLanguage(language) ? hljs.highlight(code, { language, ignoreIllegals: true }).value : null;
}
