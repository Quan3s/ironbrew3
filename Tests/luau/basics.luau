local a, b = 17, 5
print(a + b, a - b, a * b, a // b, a % b)
print("hello " .. a .. "!")

local t = {1, 2, 3, x = 9}
t[4] = 4
t.y = 10
print(#t, t[2], t.x, t.y)

local function classify(x)
    if x < 0 then
        return "neg"
    elseif x == 0 then
        return "zero"
    else
        return "pos"
    end
end

print(classify(-3), classify(0), classify(4))
print((a > b) and "gt" or "le")
