# Emits "a:b:c<TAB>value" for every string leaf that is sensitive by key or by value.
# Key rule: the last non-index path segment ends with a sensitive word, singular or plural
# (case-insensitive). Value rule: the value carries a credential segment such as "AccountKey=".
# Control characters are replaced with "?" so a value cannot split the line and slip past
# the shell; such a value then never equals an allowlisted string and fails closed.
paths(strings) as $p
| getpath($p) as $v
| ($p | map(tostring) | join(":")) as $k
| ([$p[] | select(type == "string")] | last // "") as $last
| select(
    ($last | test("(Key|Secret|Password|Pwd|Token|ConnectionString|Dsn|Certificate|Credential|Passphrase)s?$"; "i"))
    or ($v | test("(SharedAccessKey|SharedAccessSignature|AccountKey|AccessKey|Password|Pwd|client_secret|sig)="; "i"))
  )
| ($k | gsub("[[:cntrl:]]"; "?")) + "\t" + ($v | gsub("[[:cntrl:]]"; "?"))
