local s = 0

for i = 1, 10, 2 do
    s = s + i
end
print(s)

for i = 10, 1, -2 do
    s = s + i
end
print(s)

local n = 0
while n < 4 do
    n = n + 1
end
print(n)

repeat
    n = n - 1
until n == 0
print(n)

local t = {a = 1, b = 2, c = 3}
local total = 0
for _, v in pairs(t) do
    total = total + v
end
print(total)

for _, v in ipairs({4, 5, 6}) do
    total = total + v
end
print(total)
