window.vaghtNegarApi = {
    get: async function (path) {
        const response = await fetch("/" + path.replace(/^\/+/, ""), {
            method: "GET",
            credentials: "same-origin",
            headers: { "Accept": "application/json" }
        });
        return { status: response.status, body: await response.text() };
    },
    request: async function (method, path, jsonBody) {
        const response = await fetch("/" + path.replace(/^\/+/, ""), {
            method: method,
            credentials: "same-origin",
            headers: {
                "Accept": "application/json",
                "Content-Type": "application/json"
            },
            body: jsonBody
        });
        return { status: response.status, body: await response.text() };
    }
};


window.vaghtNegarAuth = {
    login: async function (mobileNumber, password, rememberMe, returnUrl) {
        try {
            const response = await fetch("/account/login", {
                method: "POST",
                credentials: "same-origin",
                headers: {
                    "Accept": "application/json",
                    "Content-Type": "application/json"
                },
                body: JSON.stringify({ mobileNumber, password, rememberMe, returnUrl })
            });
            return { status: response.status, body: await response.text() };
        } catch (error) {
            return { status: 0, body: error?.message || "خطای شبکه در ارسال درخواست ورود" };
        }
    }
};
