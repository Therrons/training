You have 3 options for accessing the app using your browser – Option 1 & 2 is when the app has been promoted and Option 3 is when you are running the app locally.

**Option 1: Via HTTPS Ingress (Recommended)**

Since you have Traefik ingress configured, access it directly:

https://localhost/health/readiness

https://localhost/health/liveness

https://localhost/swagger/index.html


**Option 2: Via Port-Forward**

```bash
# Terminal 1: Start port-forward
kubectl port-forward -n fraud-poc-api svc/fraud-poc-api 8085:8083
```

Then in your browser:

http://localhost:8085/health/readiness

http://localhost:8085/health/liveness

http://localhost:8085/swagger/index.html


**Option3: Local Running instance**

http://localhost:5237/health/readiness

http://localhost:5237/health/liveness

http://localhost:5237/swagger/index.html


If you get a certificate warning (self-signed cert) - just click "Advanced" and accept it.
