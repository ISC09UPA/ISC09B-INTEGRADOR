@echo off
title CruceSmart - Ajustar hora de la Raspberry
echo ============================================================
echo  Pone en la Raspberry la hora de esta laptop (no tiene internet).
echo  Necesita abierta la ventana de 4_CONECTAR_RASPBERRY.
echo  Pide la contrasena de la Raspberry: para entrar y para cambiar la hora.
echo ============================================================
ssh -t -o ConnectTimeout=15 ciudad@ciudad.local "echo IyEvYmluL2Jhc2gKZWNobyAnPT0gQWp1c3RhbmRvIGxhIGhvcmEgZGUgbGEgUmFzcGJlcnJ5IGNvbiBsYSBkZSBsYSBsYXB0b3AgPT0nCiMgLS0tIExhIFJhc3BiZXJyeSBubyB0aWVuZSBpbnRlcm5ldDogdG9tYSBsYSBob3JhIGRlIGxhIGxhcHRvcCAoZW5jYWJlemFkbyBEYXRlIGRlbCBiYWNrZW5kKSAtLS0KSE9SQT0kKHB5dGhvbjMgLWMgImltcG9ydCB1cmxsaWIucmVxdWVzdDtwcmludCh1cmxsaWIucmVxdWVzdC51cmxvcGVuKCdodHRwOi8vMTI3LjAuMC4xOjUxMTYvc2FsdWQnLHRpbWVvdXQ9NSkuaGVhZGVyc1snRGF0ZSddKSIgMj4vZGV2L251bGwpCmlmIFsgLW4gIiRIT1JBIiBdOyB0aGVuCiAgRElGPSQoKCAkKGRhdGUgLXUgKyVzKSAtICQoZGF0ZSAtdSAtZCAiJEhPUkEiICslcykgKSk7IERJRj0ke0RJRiMtfQogIGlmIFsgIiRESUYiIC1ndCAwIF07IHRoZW4KICAgIGVjaG8gIkxhIGhvcmEgZGUgbGEgUmFzcGJlcnJ5IG5vIGNvaW5jaWRlIGNvbiBsYSBsYXB0b3AgKGRpZmVyZW5jaWEgZGUgJERJRiBzKS4gQWp1c3RhbmRvbGEgKHBpZGUgbGEgY29udHJhc2VuYSkuLi4iCiAgICBzdWRvIC12ICYmIEhPUkE9JChweXRob24zIC1jICJpbXBvcnQgdXJsbGliLnJlcXVlc3Q7cHJpbnQodXJsbGliLnJlcXVlc3QudXJsb3BlbignaHR0cDovLzEyNy4wLjAuMTo1MTE2L3NhbHVkJyx0aW1lb3V0PTUpLmhlYWRlcnNbJ0RhdGUnXSkiKSAmJiBzdWRvIGRhdGUgLXUgLXMgIiRIT1JBIiA+L2Rldi9udWxsICYmIGVjaG8gIkhvcmEgYWp1c3RhZGE6ICQoZGF0ZSkiCiAgZmkKZmkKWyAteiAiJEhPUkEiIF0gJiYgZWNobyAnTm8gc2UgcHVkbyBsZWVyIGxhIGhvcmEgZGUgbGEgbGFwdG9wOiByZXZpc2VuIHF1ZSA0X0NPTkVDVEFSX1JBU1BCRVJSWSBzaWdhIGFiaWVydG8uJwplY2hvICJIb3JhIGFjdHVhbCBkZSBsYSBSYXNwYmVycnk6ICQoZGF0ZSkiCg== | base64 -d > /tmp/cruce_hora.sh && bash /tmp/cruce_hora.sh"
pause
