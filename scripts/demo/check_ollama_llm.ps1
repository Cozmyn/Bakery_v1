# Checks that local Ollama is available for the Docker-based demo.
# Run from the project root in PowerShell.

Write-Host "Checking Ollama version..."
ollama --version

Write-Host "\nInstalled Ollama models:"
ollama list

Write-Host "\nChecking host Ollama API..."
curl.exe http://localhost:11434/api/tags

Write-Host "\nExpected demo LLM settings:"
Write-Host "LLM__BASEURL=http://host.docker.internal:11434/v1"
Write-Host "LLM__MODEL=gemma3:270m"
Write-Host "\nIf gemma3:270m is missing, run: ollama pull gemma3:270m"
