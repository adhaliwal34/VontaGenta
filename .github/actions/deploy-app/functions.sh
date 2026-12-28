# Used by action.yml, both to release a new version and to go back to the
# previous one. Needs ENVIRONMENT.
#
# Bash ignores "set -e" in a function that's called from an "if", so these
# return their errors themselves.

app=(--name "ca-vontagenta-$ENVIRONMENT" --resource-group "rg-vontagenta-$ENVIRONMENT")

# Prints the image that visitors get, or nothing if no version has ever started.
# The app's own settings could name one that never started.
running_image() {
  local revision
  revision=$(az containerapp show "${app[@]}" \
    --query properties.latestReadyRevisionName --output tsv) || return 1
  if [[ -n "$revision" ]]; then
    az containerapp revision show "${app[@]}" --revision "$revision" \
      --query "properties.template.containers[0].image" --output tsv
  fi
}

# Switches the app to an image and waits until it's the one running. The old
# version keeps getting the visitors until the new one is ready, so checking the
# site before then would test the wrong one.
switch_to() {
  local image=$1 running
  az containerapp update "${app[@]}" --image "$image" --output none || return 1

  for _ in {1..30}; do
    running=$(running_image) || running="" # Azure may answer next time
    if [[ "$running" == "$image" ]]; then
      echo "$image is ready."
      sleep 20 # In case Azure takes a moment to send it the visitors
      return 0
    fi
    sleep 10
  done
  echo "$image didn't start."
  return 1
}

app_address() {
  local host
  host=$(az containerapp show "${app[@]}" \
    --query properties.configuration.ingress.fqdn --output tsv) || return 1
  echo "https://$host"
}

# Stops retrying after 3 minutes, so that a slow failure leaves time to go back
check_page() {
  curl --fail --silent --show-error --output /dev/null --max-time 30 \
    --retry 10 --retry-delay 5 --retry-all-errors --retry-max-time 180 "$1" || return 1
  echo "$1 works"
}
